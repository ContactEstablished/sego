using Journey.Api.Library;
using Journey.Core.Domain;

namespace Journey.Api.Jobs;

/// <summary>
/// Watches the open library's inbox/ folder (ARCHITECTURE.md §6). A file is imported once its size
/// and modified time have stopped changing for a couple of seconds, so half-copied files are left
/// alone. A periodic rescan catches anything the file-system watcher missed.
/// </summary>
public sealed class InboxWatcher(LibrarySession session, ImportJobService jobs, ILogger<InboxWatcher> logger) : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan StableFor = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RescanEvery = TimeSpan.FromSeconds(30);

    private readonly Dictionary<string, (long Size, DateTime Modified, DateTime Since)> _candidates = new(StringComparer.Ordinal);
    private FileSystemWatcher? _watcher;
    private string? _watchedRoot;
    private volatile bool _dirty = true;
    private DateTime _lastScan = DateTime.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Tick);
        try
        {
            do
            {
                try
                {
                    await TickAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning(ex, "Inbox scan failed; will retry");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _watcher?.Dispose();
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        var root = session.Root;
        if (root != _watchedRoot)
        {
            Watch(root);
        }

        if (root is null)
        {
            return;
        }

        var now = DateTime.UtcNow;
        if (!_dirty && _candidates.Count == 0 && now - _lastScan < RescanEvery)
        {
            return;
        }

        _dirty = false;
        _lastScan = now;
        var ready = Scan(Path.Combine(root, "inbox"), now);
        if (ready.Count > 0)
        {
            logger.LogInformation("Inbox: importing {Count} new file(s)", ready.Count);
            await jobs.StartAsync(ready, MediaSource.Inbox, moveToImported: true, ct);
        }
    }

    internal List<string> Scan(string inbox, DateTime now)
    {
        var ready = new List<string>();
        if (!Directory.Exists(inbox))
        {
            return ready;
        }

        var present = new HashSet<string>(StringComparer.Ordinal);
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };
        foreach (var file in Directory.EnumerateFiles(inbox, "*", options))
        {
            if (ImportJobService.IsHiddenName(inbox, file) || jobs.IsActive(file))
            {
                continue;
            }

            var info = new FileInfo(file);
            if (!info.Exists || jobs.FailedBefore(file, info.Length, info.LastWriteTimeUtc))
            {
                continue;
            }

            present.Add(file);
            if (_candidates.TryGetValue(file, out var seen) && seen.Size == info.Length && seen.Modified == info.LastWriteTimeUtc)
            {
                if (now - seen.Since >= StableFor)
                {
                    ready.Add(file);
                    _candidates.Remove(file);
                }
            }
            else
            {
                _candidates[file] = (info.Length, info.LastWriteTimeUtc, now);
            }
        }

        foreach (var gone in _candidates.Keys.Where(k => !present.Contains(k)).ToList())
        {
            _candidates.Remove(gone);
        }

        return ready;
    }

    private void Watch(string? root)
    {
        _watcher?.Dispose();
        _watcher = null;
        _candidates.Clear();
        _watchedRoot = root;
        _dirty = true;
        if (root is null)
        {
            return;
        }

        var inbox = Path.Combine(root, "inbox");
        try
        {
            Directory.CreateDirectory(inbox);
            _watcher = new FileSystemWatcher(inbox)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite,
            };
            _watcher.Created += (_, _) => _dirty = true;
            _watcher.Changed += (_, _) => _dirty = true;
            _watcher.Renamed += (_, _) => _dirty = true;
            _watcher.Error += (_, e) =>
            {
                logger.LogWarning(e.GetException(), "Inbox watcher error; falling back to rescans");
                _dirty = true;
            };
            _watcher.EnableRaisingEvents = true;
            logger.LogInformation("Watching {Inbox}", inbox);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            // Periodic rescans still work without the watcher (e.g. some network drives).
            logger.LogWarning(ex, "Could not watch {Inbox}; using periodic rescans only", inbox);
        }
    }
}
