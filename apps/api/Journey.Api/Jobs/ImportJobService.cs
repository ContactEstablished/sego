using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Journey.Api.Library;
using Journey.Core.Domain;
using Journey.Core.Library;
using Journey.Data;
using Journey.Ingest.Images;
using Journey.Ingest.Import;
using Journey.Ingest.Letters;
using Journey.Core.Templates;
using Microsoft.EntityFrameworkCore;

namespace Journey.Api.Jobs;

/// <summary>
/// Runs import jobs one at a time in the background (ARCHITECTURE.md §3). Each job's file list
/// and per-file results live in ImportJob.StateJson, so a job interrupted by quitting the app
/// carries on from where it stopped the next time the library opens.
/// </summary>
public sealed class ImportJobService : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private readonly Channel<(string Root, Guid JobId)> _queue = Channel.CreateUnbounded<(string, Guid)>();
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _running = new();
    private readonly ConcurrentDictionary<string, byte> _activeFiles = new(PathComparer);
    private readonly ConcurrentDictionary<string, (long Size, DateTime Modified)> _failedInbox = new(PathComparer);
    private readonly LibrarySession _session;
    private readonly JobHub _hub;
    private readonly TemplateCatalog _templates;
    private readonly ILogger<ImportJobService> _logger;

    public ImportJobService(LibrarySession session, JobHub hub, TemplateCatalog templates, ILogger<ImportJobService> logger)
    {
        _session = session;
        _hub = hub;
        _templates = templates;
        _logger = logger;
        _session.Opened += root => _ = ResumeAsync(root);
    }

    /// <summary>True while the file is waiting in, or being handled by, a job.</summary>
    public bool IsActive(string path) => _activeFiles.ContainsKey(path);

    /// <summary>Inbox files that failed stay put; don't retry them until they change.</summary>
    public bool FailedBefore(string path, long size, DateTime modified) =>
        _failedInbox.TryGetValue(path, out var seen) && seen.Size == size && seen.Modified == modified;

    public async Task<JobDto> StartAsync(IEnumerable<string> paths, MediaSource source, bool moveToImported, CancellationToken ct)
    {
        var root = _session.Root ?? throw new LibraryException("No journey library is open.", "Finish Setup, or open your library folder from Settings.");
        var files = ExpandPaths(paths).Where(p => _activeFiles.TryAdd(p, 0)).ToList();

        var state = new ImportJobState
        {
            Source = source,
            MoveToImported = moveToImported,
            Files = files.Select(p => new JobFile { Path = p }).ToList(),
        };
        var job = new ImportJob
        {
            // Inbox-folder and drag-and-drop imports share the inbox pipeline; Source tells them apart.
            Kind = ImportJobKind.Inbox,
            Status = ImportJobStatus.Queued,
            StateJson = JsonSerializer.Serialize(state, Json),
        };

        await using (var db = _session.CreateDbContext())
        {
            db.ImportJobs.Add(job);
            await db.SaveChangesAsync(ct);
        }

        var dto = JobDto.From(job, state);
        _hub.Publish(dto);
        await _queue.Writer.WriteAsync((root, job.Id), ct);
        return dto;
    }

    public async Task<bool> CancelAsync(Guid jobId, CancellationToken ct)
    {
        if (_running.TryGetValue(jobId, out var cts))
        {
            await cts.CancelAsync();
            return true;
        }

        // Still waiting in the queue: mark it so the runner skips it.
        await using var db = _session.CreateDbContext();
        var job = await db.ImportJobs.FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job is null || job.Status is not ImportJobStatus.Queued)
        {
            return false;
        }

        job.Status = ImportJobStatus.Cancelled;
        job.FinishedAt = DateTime.UtcNow;
        job.Summary = "Cancelled before it started.";
        await db.SaveChangesAsync(ct);
        var state = Deserialize(job.StateJson);
        ReleaseFiles(state);
        _hub.Publish(JobDto.From(job, state));
        return true;
    }

    public async Task<IReadOnlyList<JobDto>> RecentAsync(int count, CancellationToken ct)
    {
        if (!_session.IsOpen)
        {
            return [];
        }

        await using var db = _session.CreateDbContext();
        var jobs = await db.ImportJobs.AsNoTracking().OrderByDescending(j => j.Id).Take(count).ToListAsync(ct);
        return jobs.Select(j => JobDto.From(j, Deserialize(j.StateJson))).ToList();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_session.Root is { } root)
        {
            await ResumeAsync(root);
        }

        await foreach (var (jobRoot, jobId) in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await RunAsync(jobRoot, jobId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return; // app is quitting; the job stays Running and resumes next time
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Import job {JobId} crashed", jobId);
            }
        }
    }

    /// <summary>Puts unfinished jobs from this library back in the queue.</summary>
    private async Task ResumeAsync(string root)
    {
        try
        {
            await using var db = new JourneyDbContext(JourneyDbContext.OptionsFor(LibraryLayout.DatabasePath(root)));
            var unfinished = await db.ImportJobs
                .Where(j => j.Status == ImportJobStatus.Queued || j.Status == ImportJobStatus.Running)
                .OrderBy(j => j.Id)
                .ToListAsync();
            foreach (var job in unfinished)
            {
                if (_running.ContainsKey(job.Id))
                {
                    continue;
                }

                foreach (var file in Deserialize(job.StateJson)?.Files ?? [])
                {
                    if (file.Status == JobFileStatus.Pending)
                    {
                        _activeFiles.TryAdd(file.Path, 0);
                    }
                }

                await _queue.Writer.WriteAsync((root, job.Id));
                _logger.LogInformation("Resuming import job {JobId}", job.Id);
            }
        }
        catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Could not look for unfinished import jobs in {Root}", root);
        }
    }

    private async Task RunAsync(string root, Guid jobId, CancellationToken stoppingToken)
    {
        await using var db = new JourneyDbContext(JourneyDbContext.OptionsFor(LibraryLayout.DatabasePath(root)));
        var job = await db.ImportJobs.FirstOrDefaultAsync(j => j.Id == jobId, stoppingToken);
        if (job is null || job.Status is not (ImportJobStatus.Queued or ImportJobStatus.Running))
        {
            return;
        }

        var state = Deserialize(job.StateJson) ?? new ImportJobState();
        var journey = await db.Journeys.AsNoTracking().FirstAsync(stoppingToken);
        var terms = _templates.Find(journey.TemplateKey)?.Terms;
        var entry = (terms?.GetValueOrDefault("entry") ?? "letter", terms?.GetValueOrDefault("entries") ?? "letters");
        var calendar = new JourneyCalendar(journey.StartDate, journey.TimeZoneId);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        _running[jobId] = cts;
        try
        {
            job.Status = ImportJobStatus.Running;
            job.StartedAt ??= DateTime.UtcNow;
            await SaveAsync(db, job, state, CancellationToken.None);

            foreach (var file in state.Files.Where(f => f.Status == JobFileStatus.Pending))
            {
                cts.Token.ThrowIfCancellationRequested();
                await ProcessFileAsync(db, root, state, file, calendar, cts.Token);
                _activeFiles.TryRemove(file.Path, out _);
                await SaveAsync(db, job, state, CancellationToken.None);
            }

            await PlaceByAreaAsync(db, CancellationToken.None);
            job.Status = ImportJobStatus.Succeeded;
            job.FinishedAt = DateTime.UtcNow;
            job.Summary = Summarize(state, entry);
            await SaveAsync(db, job, state, CancellationToken.None);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            await PlaceByAreaAsync(db, CancellationToken.None);
            job.Status = ImportJobStatus.Cancelled;
            job.FinishedAt = DateTime.UtcNow;
            job.Summary = "Stopped. " + Summarize(state, entry);
            await SaveAsync(db, job, state, CancellationToken.None);
            ReleaseFiles(state);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Import job {JobId} failed", jobId);
            job.Status = ImportJobStatus.Failed;
            job.FinishedAt = DateTime.UtcNow;
            job.Error = "The import stopped because of an unexpected problem. Try again; if it keeps happening, restart the app.";
            job.Summary = Summarize(state, entry);
            await SaveAsync(db, job, state, CancellationToken.None);
            ReleaseFiles(state);
        }
        finally
        {
            _running.TryRemove(jobId, out _);
        }
    }

    /// <summary>New items without GPS go to the area served on their date (ARCHITECTURE.md §7).</summary>
    private async Task PlaceByAreaAsync(JourneyDbContext db, CancellationToken ct)
    {
        try
        {
            db.ChangeTracker.Clear();
            await LocationUpdater.ResolveAllAsync(db, ct);
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            // Placement is re-run on the next change; an import never fails because of it.
            _logger.LogWarning(ex, "Could not place new items by area");
        }
    }

    private async Task ProcessFileAsync(JourneyDbContext db, string root, ImportJobState state, JobFile file, JourneyCalendar calendar, CancellationToken ct)
    {
        if (!File.Exists(file.Path))
        {
            file.Status = JobFileStatus.Failed;
            file.Message = $"\"{Path.GetFileName(file.Path)}\" was moved or deleted before it could be imported.";
            return;
        }

        bool inLibrary;
        if (MediaTypes.IsEmail(file.Path))
        {
            // A saved email is a letter; its attachments go through the common pipeline inside.
            var letter = await LetterImporter.ImportEmlAsync(db, root, file.Path, calendar, ct);
            db.ChangeTracker.Clear();
            file.Status = ImportJobState.StatusFor(letter.Kind);
            file.Message = letter.Message;
            file.LetterId = letter.LetterId;
            inLibrary = letter.IsInLibrary;
            foreach (var mediaId in letter.NewMediaIds)
            {
                await MakeDerivedAsync(db, root, mediaId, ct);
            }
        }
        else
        {
            var outcome = await MediaImporter.ImportFileAsync(db, root, file.Path, state.Source, calendar, ct);
            db.ChangeTracker.Clear();
            file.Status = ImportJobState.StatusFor(outcome.Kind);
            file.Message = outcome.Message;
            file.MediaId = outcome.MediaId;
            inLibrary = outcome.IsInLibrary;

            if (outcome.Kind == ImportOutcomeKind.Imported && outcome.MediaId is { } id)
            {
                await MakeDerivedAsync(db, root, id, ct);
            }
        }

        if (state.MoveToImported)
        {
            if (inLibrary)
            {
                MoveToImported(root, file.Path);
            }
            else
            {
                var info = new FileInfo(file.Path);
                if (info.Exists)
                {
                    _failedInbox[file.Path] = (info.Length, info.LastWriteTimeUtc);
                }
            }
        }
    }

    private async Task MakeDerivedAsync(JourneyDbContext db, string root, Guid mediaId, CancellationToken ct)
    {
        var item = await db.MediaItems.FirstAsync(m => m.Id == mediaId, ct);
        try
        {
            var size = await Task.Run(() => DerivedImages.Ensure(root, item), ct);
            if (size is { } s)
            {
                item.Width = s.Width;
                item.Height = s.Height;
                await db.SaveChangesAsync(ct);
            }
        }
        catch (ImageMagick.MagickException ex)
        {
            // The original is safely in the library; the grid shows a placeholder instead of a thumbnail.
            _logger.LogWarning(ex, "Could not make preview images for {MediaId}", mediaId);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    private void MoveToImported(string root, string path)
    {
        var inbox = Path.Combine(root, "inbox");
        var relative = Path.GetRelativePath(inbox, path);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            return; // not from the inbox folder; never move other people's files
        }

        var dest = Path.Combine(inbox, ".imported", relative);
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        var stem = Path.Combine(Path.GetDirectoryName(dest)!, Path.GetFileNameWithoutExtension(dest));
        var ext = Path.GetExtension(dest);
        for (var n = 2; File.Exists(dest); n++)
        {
            dest = $"{stem} ({n}){ext}";
        }

        try
        {
            File.Move(path, dest);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Imported {Path} but could not move it to inbox/.imported", path);
        }
    }

    private async Task SaveAsync(JourneyDbContext db, ImportJob job, ImportJobState state, CancellationToken ct)
    {
        var total = state.Files.Count;
        job.Progress = total == 0 ? 1 : (double)state.Files.Count(f => f.Status != JobFileStatus.Pending) / total;
        job.StateJson = JsonSerializer.Serialize(state, Json);
        db.ImportJobs.Update(job);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        _hub.Publish(JobDto.From(job, state));
    }

    private void ReleaseFiles(ImportJobState? state)
    {
        foreach (var f in state?.Files ?? [])
        {
            _activeFiles.TryRemove(f.Path, out _);
        }
    }

    private static string Summarize(ImportJobState state, (string One, string Many) entry)
    {
        var letters = state.Files.Count(f => f.Status == JobFileStatus.Imported && f.LetterId is not null);
        var imported = state.Files.Count(f => f.Status == JobFileStatus.Imported && f.LetterId is null);
        var dupes = state.Files.Count(f => f.Status == JobFileStatus.Duplicate);
        var problems = state.Files.Count(f => f.Status is JobFileStatus.Failed or JobFileStatus.Unsupported);
        var parts = new List<string>();
        if (imported > 0 || letters == 0) parts.Add(imported == 1 ? "1 new item added" : $"{imported} new items added");
        if (letters > 0) parts.Add(letters == 1 ? $"1 {entry.One} added" : $"{letters} {entry.Many} added");
        if (dupes > 0) parts.Add(dupes == 1 ? "1 was already in your library" : $"{dupes} were already in your library");
        if (problems > 0) parts.Add(problems == 1 ? "1 couldn't be imported" : $"{problems} couldn't be imported");
        return string.Join(", ", parts) + ".";
    }

    internal static ImportJobState? Deserialize(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ImportJobState>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Files stay files; folders become every file inside them (skipping hidden ones).</summary>
    internal static IEnumerable<string> ExpandPaths(IEnumerable<string> paths)
    {
        var seen = new HashSet<string>(PathComparer);
        foreach (var raw in paths)
        {
            var path = Path.GetFullPath(raw);
            if (File.Exists(path))
            {
                if (seen.Add(path)) yield return path;
            }
            else if (Directory.Exists(path))
            {
                var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System, IgnoreInaccessible = true };
                foreach (var file in Directory.EnumerateFiles(path, "*", options).Order(PathComparer))
                {
                    if (!IsHiddenName(path, file) && seen.Add(file)) yield return file;
                }
            }
        }
    }

    /// <summary>Anything under a folder or file whose name starts with "." (e.g. .imported, .DS_Store).</summary>
    internal static bool IsHiddenName(string baseDir, string file) =>
        Path.GetRelativePath(baseDir, file).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(part => part.StartsWith('.'));
}
