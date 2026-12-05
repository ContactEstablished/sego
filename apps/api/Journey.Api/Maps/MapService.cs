using System.Globalization;
using Journey.Api.Library;
using Journey.Core.Domain;
using Journey.Core.Library;
using Journey.Data;
using Journey.Ingest.Maps;
using Microsoft.EntityFrameworkCore;

namespace Journey.Api.Maps;

public sealed record MapBoxRequest(double CenterLat, double CenterLon, double WidthKm);

public sealed record MapDownloadRequest(MapBoxRequest? City, bool Overview);

public sealed record MapPlanDto(
    MapFileKind Kind, string Build, double MinLon, double MinLat, double MaxLon, double MaxLat,
    int MaxZoom, long SizeBytes, int Tiles, bool Fits, string? Problem);

public enum MapJobStatus { Idle, Running, Succeeded, Failed, Cancelled }

public sealed record MapJobDto(MapJobStatus Status, MapFileKind? Current, long BytesDone, long BytesTotal, string? Message, string? Error);

public sealed record MapFileDto(Guid Id, MapFileKind Kind, string Url, double MinLon, double MinLat, double MaxLon, double MaxLat,
    int MinZoom, int MaxZoom, long SizeBytes, string SourceBuild, DateTime DownloadedAtUtc);

/// <summary>
/// Plans and downloads the offline maps (ARCHITECTURE.md §8): a detailed city map and a small overview
/// for the whole-journey view. One download at a time; progress is polled from /api/maps.
/// </summary>
public sealed class MapService(LibrarySession session, IMapSource mapSource, ILogger<MapService> logger) : IDisposable
{
    public const long CityBudget = 150L * 1024 * 1024;
    public const int CityMaxZoom = 15;
    public const int CityMinUsefulZoom = 12;
    public const long OverviewBudget = 30L * 1024 * 1024;
    public const int OverviewMaxZoom = 8;
    public const double MinWidthKm = 2;
    public const double MaxWidthKm = 800;

    private readonly SemaphoreSlim _planGate = new(1, 1);
    private readonly Lock _gate = new();
    private (string Build, string Schema, IRangeSource Source, DirectoryCache Cache, DateTime Opened)? _open;
    private MapJobDto _job = new(MapJobStatus.Idle, null, 0, 0, null, null);
    private CancellationTokenSource? _cts;

    public MapJobDto Job
    {
        get { lock (_gate) return _job; }
    }

    public static MapFileDto ToDto(MapFile f) => new(f.Id, f.Kind, $"/api/maps/files/{f.Id}", f.MinLon, f.MinLat, f.MaxLon, f.MaxLat,
        f.MinZoom, f.MaxZoom, f.SizeBytes, f.SourceBuild, f.DownloadedAtUtc);

    public static GeoBox CityBox(MapBoxRequest r)
    {
        if (!double.IsFinite(r.CenterLat) || !double.IsFinite(r.CenterLon) || r.CenterLat is < -85 or > 85 || r.CenterLon is < -180 or > 180)
        {
            throw new MapProblemException("That place couldn't be used for the map.", "Search for the city again and pick it from the list.");
        }
        var width = Math.Clamp(r.WidthKm, MinWidthKm, MaxWidthKm);
        return GeoBox.Around(r.CenterLat, r.CenterLon, width / 2);
    }

    /// <summary>A box around home, training places, the city and the city map, for the whole-journey view.</summary>
    public static GeoBox? OverviewBox(JourneyInfo journey, IEnumerable<Chapter> chapters, MapFile? city)
    {
        var points = new List<(double Lat, double Lon)>();
        if (journey.HomeLat is { } hl && journey.HomeLon is { } ho) points.Add((hl, ho));
        if (journey.MainCityLat is { } ml && journey.MainCityLon is { } mo) points.Add((ml, mo));
        points.AddRange(chapters.Where(c => c.PlaceLat is not null && c.PlaceLon is not null).Select(c => (c.PlaceLat!.Value, c.PlaceLon!.Value)));
        if (city is not null)
        {
            points.Add((city.MinLat, city.MinLon));
            points.Add((city.MaxLat, city.MaxLon));
        }
        if (points.Count == 0) return null;

        var (minLat, maxLat) = (points.Min(p => p.Lat), points.Max(p => p.Lat));
        var (minLon, maxLon) = (points.Min(p => p.Lon), points.Max(p => p.Lon));
        // Pad 15% on every side, and at least 2° across so a single place still gets some context.
        var padLat = Math.Max((maxLat - minLat) * 0.15, Math.Max(0, (2 - (maxLat - minLat)) / 2));
        var padLon = Math.Max((maxLon - minLon) * 0.15, Math.Max(0, (2 - (maxLon - minLon)) / 2));
        return new GeoBox(
            Math.Max(-180, minLon - padLon), Math.Max(-85, minLat - padLat),
            Math.Min(180, maxLon + padLon), Math.Min(85, maxLat + padLat)).Validated();
    }

    public async Task<MapPlanDto> PlanAsync(MapFileKind kind, MapBoxRequest? city, CancellationToken ct)
    {
        var box = await BoxForAsync(kind, city, ct);
        var (build, _, _, plan) = await PlanBoxAsync(kind, box, ct);
        return Describe(kind, build, plan);
    }

    public MapJobDto Start(MapDownloadRequest request)
    {
        var root = session.Root ?? throw new MapProblemException("No journey library is open.", "Finish Setup, or open your library folder from Settings.");
        if (request.City is null && !request.Overview)
        {
            throw new MapProblemException("Nothing was chosen to download.", "Pick the city first.");
        }
        lock (_gate)
        {
            if (_job.Status == MapJobStatus.Running) return _job;
            _cts?.Dispose();
            _cts = new CancellationTokenSource();
            _job = new MapJobDto(MapJobStatus.Running, request.City is not null ? MapFileKind.City : MapFileKind.Overview, 0, 0, "Getting ready…", null);
        }
        var token = _cts.Token;
        _ = Task.Run(() => RunAsync(root, request, token), CancellationToken.None);
        return Job;
    }

    public void Dispose()
    {
        _cts?.Dispose();
        _planGate.Dispose();
    }

    public bool Cancel()
    {
        lock (_gate)
        {
            if (_job.Status != MapJobStatus.Running || _cts is null) return false;
            _cts.Cancel();
            return true;
        }
    }

    private async Task RunAsync(string root, MapDownloadRequest request, CancellationToken ct)
    {
        try
        {
            if (request.City is { } city)
            {
                await DownloadAsync(root, MapFileKind.City, CityBox(city), ct);
            }
            if (request.Overview)
            {
                // The overview box depends on the city map just downloaded; it's optional, so a missing
                // home town or training place just makes it smaller.
                var box = await BoxForAsync(MapFileKind.Overview, null, ct);
                await DownloadAsync(root, MapFileKind.Overview, box, ct);
            }
            Set(j => j with { Status = MapJobStatus.Succeeded, Message = "The map is ready. It works without the internet from now on." });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Set(j => j with { Status = MapJobStatus.Cancelled, Message = "Download stopped. Nothing was changed." });
        }
        catch (MapProblemException p)
        {
            Set(j => j with { Status = MapJobStatus.Failed, Error = p.Message + " " + p.WhatToDo });
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or InvalidDataException or System.Text.Json.JsonException)
        {
            logger.LogWarning(ex, "Map download failed");
            Set(j => j with { Status = MapJobStatus.Failed, Error = "The map couldn't be downloaded. Check the internet connection and try again." });
        }
        catch (IOException ex)
        {
            logger.LogWarning(ex, "Map could not be saved");
            Set(j => j with { Status = MapJobStatus.Failed, Error = "The map couldn't be saved in your library folder. Check there's free space on the disk and try again." });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Map download failed unexpectedly");
            Set(j => j with { Status = MapJobStatus.Failed, Error = "The map download stopped because of an unexpected problem. Try again; if it keeps happening, restart the app." });
        }
    }

    private async Task DownloadAsync(string root, MapFileKind kind, GeoBox box, CancellationToken ct)
    {
        Set(j => j with { Current = kind, BytesDone = 0, BytesTotal = 0, Message = kind == MapFileKind.City ? "Working out the city map…" : "Working out the overview map…" });
        var (build, schema, source, plan) = await PlanBoxAsync(kind, box, ct);
        var described = Describe(kind, build, plan);
        if (!described.Fits) throw new MapProblemException(described.Problem!, "Make the map area smaller and try again.");

        var dir = Path.Combine(root, "maps");
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, $".download-{Guid.NewGuid():N}.tmp");
        var name = $"{kind.ToString().ToLowerInvariant()}-{build}.pmtiles";
        var final = Path.Combine(dir, name);
        for (var n = 2; File.Exists(final); n++) final = Path.Combine(dir, $"{kind.ToString().ToLowerInvariant()}-{build}-{n}.pmtiles");

        Set(j => j with { BytesTotal = described.SizeBytes, Message = kind == MapFileKind.City ? "Downloading the city map…" : "Downloading the overview map…" });
        var progress = new Progress<ExtractProgress>(p => Set(j => j with { BytesDone = p.BytesDone, BytesTotal = p.BytesTotal }));
        try
        {
            await using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                await PmTilesExtractor.WriteAsync(source, plan, described.MaxZoom, fs, progress, ct);
            }
            File.Move(temp, final);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }

        await using var db = session.CreateDbContext();
        var old = await db.MapFiles.Where(f => f.Kind == kind).ToListAsync(CancellationToken.None);
        db.MapFiles.RemoveRange(old);
        db.MapFiles.Add(new MapFile
        {
            Kind = kind,
            RelativePath = LibraryLayout.ToRelative(root, final),
            MinLon = box.MinLon, MinLat = box.MinLat, MaxLon = box.MaxLon, MaxLat = box.MaxLat,
            MinZoom = plan.MinZoom,
            MaxZoom = described.MaxZoom,
            SizeBytes = new FileInfo(final).Length,
            SourceBuild = build,
            SchemaVersion = schema,
        });
        await db.SaveChangesAsync(CancellationToken.None);
        foreach (var f in old)
        {
            TryDelete(LibraryLayout.ToAbsolute(root, f.RelativePath));
        }
    }

    private async Task<GeoBox> BoxForAsync(MapFileKind kind, MapBoxRequest? city, CancellationToken ct)
    {
        if (kind == MapFileKind.City)
        {
            return CityBox(city ?? throw new MapProblemException("Pick the city first.", "Search for the city and pick it from the list."));
        }
        if (!session.IsOpen) throw new MapProblemException("No journey library is open.", "Finish Setup, or open your library folder from Settings.");
        await using var db = session.CreateDbContext();
        var journey = await db.Journeys.AsNoTracking().FirstAsync(ct);
        var chapters = await db.Chapters.AsNoTracking().ToListAsync(ct);
        var cityMap = await db.MapFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Kind == MapFileKind.City, ct);
        return OverviewBox(journey, chapters, cityMap)
            ?? throw new MapProblemException("The overview map needs the main city or home town.", "Pick the main city first.");
    }

    private async Task<(string Build, string Schema, IRangeSource Source, ExtractPlan Plan)> PlanBoxAsync(MapFileKind kind, GeoBox box, CancellationToken ct)
    {
        await _planGate.WaitAsync(ct);
        try
        {
            // The newest build changes daily; reuse the open one for half an hour so dragging the size
            // slider re-plans from cached directories.
            if (_open is null || DateTime.UtcNow - _open.Value.Opened > TimeSpan.FromMinutes(30))
            {
                var (build, schema, source) = await mapSource.OpenAsync(ct);
                _open = (build, schema, source, new DirectoryCache(), DateTime.UtcNow);
            }
            var maxZoom = kind == MapFileKind.City ? CityMaxZoom : OverviewMaxZoom;
            var open = _open.Value;
            var plan = await PmTilesExtractor.PlanAsync(open.Source, box, 0, maxZoom, ct, open.Cache);
            return (open.Build, open.Schema, open.Source, plan);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or FileNotFoundException or InvalidOperationException
            or System.Text.Json.JsonException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            _open = null;
            logger.LogWarning(ex, "Could not reach the map source");
            throw new MapProblemException("The map service couldn't be reached.", "Check the internet connection and try again.");
        }
        finally
        {
            _planGate.Release();
        }
    }

    private static MapPlanDto Describe(MapFileKind kind, string build, ExtractPlan plan)
    {
        var (budget, floor) = kind == MapFileKind.City ? (CityBudget, CityMinUsefulZoom) : (OverviewBudget, 2);
        var maxZoom = plan.ChooseMaxZoom(budget, floor);
        var size = plan.BytesUpTo[maxZoom];
        var fits = size <= budget;
        var b = plan.Box;
        return new MapPlanDto(kind, build, b.MinLon, b.MinLat, b.MaxLon, b.MaxLat, maxZoom, size, plan.TilesUpTo(maxZoom), fits,
            fits ? null : $"That area is too big to download ({Mb(size)} even with less detail).");
    }

    private static string Mb(long bytes) => (bytes / 1024d / 1024d).ToString("0", CultureInfo.InvariantCulture) + " MB";

    private void Set(Func<MapJobDto, MapJobDto> change)
    {
        lock (_gate) _job = change(_job);
    }

    private void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException ex)
        {
            // Probably open in the map view; it's just an old file, the new one is already in use.
            logger.LogInformation(ex, "Old map file {Path} is still in use", path);
        }
        catch (UnauthorizedAccessException ex)
        {
            logger.LogInformation(ex, "Old map file {Path} could not be removed", path);
        }
    }
}

/// <summary>A map problem to show the user as-is (what happened + what to do).</summary>
public sealed class MapProblemException(string whatHappened, string whatToDo) : Exception(whatHappened)
{
    public string WhatToDo { get; } = whatToDo;
}
