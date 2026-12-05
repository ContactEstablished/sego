using System.Text.Json;
using Journey.Api.Endpoints;
using Journey.Api.Library;
using Journey.Core.Configuration;
using Journey.Core.Domain;
using Journey.Core.Library;
using Journey.Core.Site;
using Journey.Core.Templates;
using Journey.Export;
using Microsoft.EntityFrameworkCore;

namespace Journey.Api.Export;

public sealed record ExportStartRequest(Edition Edition, ExportTarget Target);

public enum ExportJobStatus { Idle, Running, Succeeded, Failed, Cancelled }

public sealed record ExportBuildDto(
    string Name, Edition Edition, ExportTarget Target, DateTime BuiltAtUtc, long Bytes, int Files, int Letters,
    int Photos, int VoiceNotes, int Missing, bool ZoomableMap, bool MapPictures);

public sealed record ExportJobDto(
    ExportJobStatus Status, Edition? Edition, ExportTarget? Target, int Done, int Total, string? Message, string? Error, ExportBuildDto? Result);

public sealed record MapPictureDto(MapFileKind Kind, Guid MapFileId, string Theme, int Width, int Height);

public sealed record ExportStatusDto(ExportJobDto Job, IReadOnlyList<ExportBuildDto> Builds, string Theme, IReadOnlyList<MapPictureDto> MapPictures);

/// <summary>
/// Builds the follower site into the library's <c>exports/</c> folder (ARCHITECTURE.md §9), one build at a
/// time, with progress polled from <c>/api/export</c>. The studio first sends the map pictures
/// (<see cref="SaveMapPictureAsync"/>) that sites opened from a folder show instead of the zoomable map.
/// </summary>
public sealed class ExportService(LibrarySession session, TemplateCatalog templates, ISiteBundle bundle, ILogger<ExportService> logger) : IDisposable
{
    public const long MaxPictureBytes = 15L * 1024 * 1024;
    private const string PicturesDir = "derived/maps";

    private static readonly JsonSerializerOptions Json = JsonDefaults.Options;

    private readonly Lock _gate = new();
    private ExportJobDto _job = new(ExportJobStatus.Idle, null, null, 0, 0, null, null, null);
    private CancellationTokenSource? _cts;

    public ExportJobDto Job
    {
        get { lock (_gate) return _job; }
    }

    public void Dispose() => _cts?.Dispose();

    /// <summary>The journey's site theme ("keepsake" or "starlight"), from its saved look.</summary>
    public static string ThemeOf(JourneyInfo journey)
    {
        try
        {
            if (journey.ThemeJson is { } json && JsonDocument.Parse(json).RootElement.TryGetProperty("theme", out var t)
                && t.GetString() is "keepsake" or "starlight")
            {
                return t.GetString()!;
            }
        }
        catch (JsonException)
        {
            // fall through to the default
        }

        return AppConfig.Current.DefaultTheme is "starlight" ? "starlight" : "keepsake";
    }

    public async Task<ExportStatusDto> StatusAsync(CancellationToken ct)
    {
        var root = session.Root ?? throw NoLibrary();
        await using var db = session.CreateDbContext();
        var journey = await db.Journeys.AsNoTracking().FirstAsync(ct);
        var pictures = ReadPictures(root).Select(p => new MapPictureDto(p.Kind, p.MapFileId, p.Theme, p.Width, p.Height)).ToList();
        return new ExportStatusDto(Job, Builds(root), ThemeOf(journey), pictures);
    }

    public static IReadOnlyList<ExportBuildDto> Builds(string root)
    {
        var exports = Path.Combine(root, "exports");
        if (!Directory.Exists(exports))
        {
            return [];
        }

        return Directory.EnumerateDirectories(exports)
            .Where(d => !Path.GetFileName(d).StartsWith('.'))
            .Select(d => (Dir: d, Manifest: SiteExporter.ReadManifest(d)))
            .Where(x => x.Manifest is not null)
            .Select(x => ToDto(Path.GetFileName(x.Dir), x.Manifest!))
            .OrderByDescending(b => b.BuiltAtUtc)
            .Take(20)
            .ToList();
    }

    private static ExportBuildDto ToDto(string name, ExportManifest m) =>
        new(name, m.Edition, m.Target, m.BuiltAtUtc, m.Bytes, m.Files, m.Letters, m.Photos, m.VoiceNotes, m.Missing, m.ZoomableMap, m.MapPictures);

    /// <summary>Stores the studio's picture of a map (JPEG), for sites opened from a folder.</summary>
    public async Task SaveMapPictureAsync(StaticMapImage meta, Stream jpeg, CancellationToken ct)
    {
        var root = session.Root ?? throw NoLibrary();
        if (meta.Theme is not ("keepsake" or "starlight")
            || !double.IsFinite(meta.West) || !double.IsFinite(meta.East) || !double.IsFinite(meta.South) || !double.IsFinite(meta.North)
            || meta.West >= meta.East || meta.South >= meta.North || meta.South < -86 || meta.North > 86 || meta.West < -181 || meta.East > 181
            || meta.Width is < 100 or > 8192 || meta.Height is < 100 or > 8192)
        {
            throw new ExportProblemException("The picture of the map came out wrong.", "Build the site again.");
        }

        await using (var db = session.CreateDbContext())
        {
            if (!await db.MapFiles.AnyAsync(f => f.Id == meta.MapFileId && f.Kind == meta.Kind, ct))
            {
                throw new ExportProblemException("That map isn't in the library any more.", "Build the site again.");
            }
        }

        var dir = Path.Combine(root, PicturesDir);
        Directory.CreateDirectory(dir);
        var name = $"{meta.Kind.ToString().ToLowerInvariant()}-{meta.Theme}";
        var temp = Path.Combine(dir, $".{name}-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var fs = File.Create(temp))
            {
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await jpeg.ReadAsync(buffer, ct)) > 0)
                {
                    total += read;
                    if (total > MaxPictureBytes)
                    {
                        throw new ExportProblemException("The picture of the map is too big.", "Build the site again.");
                    }

                    await fs.WriteAsync(buffer.AsMemory(0, read), ct);
                }
            }

            var head = new byte[3];
            await using (var check = File.OpenRead(temp))
            {
                if (await check.ReadAtLeastAsync(head, 3, throwOnEndOfStream: false, ct) < 3 || head[0] != 0xFF || head[1] != 0xD8 || head[2] != 0xFF)
                {
                    throw new ExportProblemException("The picture of the map came out wrong.", "Build the site again.");
                }
            }

            File.Move(temp, Path.Combine(dir, name + ".jpg"), overwrite: true);
            var stored = meta with { RelativePath = $"{PicturesDir}/{name}.jpg" };
            await File.WriteAllTextAsync(Path.Combine(dir, name + ".json"), JsonSerializer.Serialize(stored, Json), ct);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static List<StaticMapImage> ReadPictures(string root)
    {
        var dir = Path.Combine(root, PicturesDir);
        if (!Directory.Exists(dir))
        {
            return [];
        }

        var list = new List<StaticMapImage>();
        foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
        {
            try
            {
                if (JsonSerializer.Deserialize<StaticMapImage>(File.ReadAllText(file), Json) is { } img
                    && File.Exists(LibraryLayout.ToAbsolute(root, img.RelativePath)))
                {
                    list.Add(img);
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                // a damaged note just means that picture is made again next time
            }
        }

        return list;
    }

    public ExportJobDto Start(ExportStartRequest request)
    {
        var root = session.Root ?? throw NoLibrary();
        lock (_gate)
        {
            if (_job.Status == ExportJobStatus.Running) return _job;
            _cts?.Dispose();
            _cts = new CancellationTokenSource();
            _job = new ExportJobDto(ExportJobStatus.Running, request.Edition, request.Target, 0, 0, "Getting ready…", null, null);
        }

        var token = _cts.Token;
        _ = Task.Run(() => RunAsync(root, request, token), CancellationToken.None);
        return Job;
    }

    public bool Cancel()
    {
        lock (_gate)
        {
            if (_job.Status != ExportJobStatus.Running || _cts is null) return false;
            _cts.Cancel();
            return true;
        }
    }

    private async Task RunAsync(string root, ExportStartRequest request, CancellationToken ct)
    {
        try
        {
            SiteInput input;
            DateOnly today;
            await using (var db = session.CreateDbContext())
            {
                (input, today) = await SiteEndpoints.LoadInputAsync(db, templates, ct);
            }

            var progress = new Progress<ExportProgress>(p => Set(j => j with { Done = p.Done, Total = p.Total, Message = p.Message }));
            var result = await SiteExporter.ExportAsync(
                new ExportRequest(root, input, request.Edition, request.Target, today, DateTime.UtcNow, ThemeOf(input.Journey),
                    bundle, ReadPictures(root), AppConfig.Current.AppName, AppConfig.Current.Version),
                progress, ct);
            var dto = ToDto(result.FolderName, result.Manifest);
            Set(j => j with { Status = ExportJobStatus.Succeeded, Done = j.Total, Message = "The site is ready.", Result = dto });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Set(j => j with { Status = ExportJobStatus.Cancelled, Message = "Stopped. Nothing was changed." });
        }
        catch (ExportProblemException p)
        {
            Set(j => j with { Status = ExportJobStatus.Failed, Error = p.Message + " " + p.WhatToDo });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Export could not be written");
            Set(j => j with
            {
                Status = ExportJobStatus.Failed,
                Error = "The site couldn't be written into your library folder. Check there's free space on the disk, close any window showing the exports folder, and try again.",
            });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Export failed unexpectedly");
            Set(j => j with { Status = ExportJobStatus.Failed, Error = "Building the site stopped because of an unexpected problem. Try again; if it keeps happening, restart the app." });
        }
    }

    private void Set(Func<ExportJobDto, ExportJobDto> change)
    {
        lock (_gate)
        {
            _job = change(_job);
        }
    }

    private static ExportProblemException NoLibrary() =>
        new("No journey library is open.", "Finish Setup, or open your library folder from Settings.");
}
