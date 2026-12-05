using Journey.Core.Configuration;
using Journey.Core.Library;
using Journey.Data;

namespace Journey.Api.Library;

/// <summary>Which library folder is open in this process. One at a time.</summary>
public sealed class LibrarySession(AppSettingsStore settings, ILogger<LibrarySession> logger)
{
    private readonly Lock _gate = new();
    private string? _root;

    public string? Root
    {
        get { lock (_gate) { return _root; } }
    }

    public bool IsOpen => Root is not null;

    /// <summary>Raised after a library is opened or created (argument: its root folder).</summary>
    public event Action<string>? Opened;

    public JourneyDbContext CreateDbContext()
    {
        var root = Root ?? throw new LibraryException("No journey library is open.", "Finish Setup, or open your library folder from Settings.");
        return new JourneyDbContext(JourneyDbContext.OptionsFor(LibraryLayout.DatabasePath(root)));
    }

    public void SetOpen(string root)
    {
        lock (_gate) { _root = root; }
        settings.RememberLibrary(root);
        Opened?.Invoke(root);
    }

    /// <summary>Re-opens the last library on startup. A missing or broken library just leaves Setup showing.</summary>
    public async Task TryOpenLastAsync(CancellationToken ct)
    {
        var last = settings.Load().LastLibraryPath;
        if (string.IsNullOrEmpty(last))
        {
            return;
        }

        try
        {
            var result = await LibraryService.OpenAsync(last, ct);
            lock (_gate) { _root = result.Root; }
            Opened?.Invoke(result.Root);
            if (result.BackupPath is not null)
            {
                logger.LogInformation("Backed up {Db} before migrating to {Backup}", LibraryLayout.DatabaseFile, result.BackupPath);
            }
        }
        catch (Exception ex) when (ex is LibraryException or IOException or Microsoft.Data.Sqlite.SqliteException)
        {
            logger.LogWarning(ex, "Could not reopen the last library at {Path}", last);
        }
    }
}
