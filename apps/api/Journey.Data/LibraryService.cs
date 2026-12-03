using Journey.Core.Domain;
using Journey.Core.Library;
using Microsoft.EntityFrameworkCore;

namespace Journey.Data;

/// <summary>Thrown with a plain-language message that can be shown to the user as-is.</summary>
public sealed class LibraryException(string message, string? whatToDo = null) : Exception(message)
{
    public string? WhatToDo { get; } = whatToDo;
}

public sealed record LibraryOpenResult(string Root, bool Created, string? BackupPath, IReadOnlyList<string> AppliedMigrations);

/// <summary>Creates and opens library folders: folder layout, database, backup-before-migrate.</summary>
public static class LibraryService
{
    public static async Task<LibraryOpenResult> CreateAsync(string root, JourneyInfo journey, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(journey);
        root = NormalizeRoot(root);

        if (File.Exists(LibraryLayout.DatabasePath(root)))
        {
            throw new LibraryException(
                "That folder already holds a journey library.",
                "Choose \"Open an existing library\" instead, or pick an empty folder.");
        }

        if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
        {
            throw new LibraryException(
                "That folder isn't empty.",
                "Pick an empty folder, or type a new folder name and it will be created for you.");
        }

        try
        {
            Directory.CreateDirectory(root);
            foreach (var folder in LibraryLayout.Folders)
            {
                Directory.CreateDirectory(Path.Combine(root, folder));
            }

            await File.WriteAllTextAsync(Path.Combine(root, LibraryLayout.MarkerFile), "Journey Studio library. Keep this folder together; copy all of it to move it.\n", ct);
        }
        catch (UnauthorizedAccessException)
        {
            throw new LibraryException("The app isn't allowed to create files in that folder.", "Pick a folder in your Documents or another folder you own.");
        }
        catch (IOException ex)
        {
            throw new LibraryException($"The library folder couldn't be created ({ex.Message}).", "Check the disk has space and the folder name is valid, then try again.");
        }

        await using var db = new JourneyDbContext(JourneyDbContext.OptionsFor(LibraryLayout.DatabasePath(root)));
        var migrations = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
        await db.Database.MigrateAsync(ct);
        db.Journeys.Add(journey);
        await db.SaveChangesAsync(ct);

        return new LibraryOpenResult(root, Created: true, BackupPath: null, migrations);
    }

    public static async Task<LibraryOpenResult> OpenAsync(string root, CancellationToken ct = default)
    {
        root = NormalizeRoot(root);
        var dbPath = LibraryLayout.DatabasePath(root);
        if (!File.Exists(dbPath))
        {
            throw new LibraryException(
                "That folder isn't a journey library (there's no journey.db inside it).",
                "Pick the folder you chose when you first set up the journey, or create a new library.");
        }

        // Make sure any folders added by newer versions exist.
        foreach (var folder in LibraryLayout.Folders)
        {
            Directory.CreateDirectory(Path.Combine(root, folder));
        }

        List<string> pending;
        await using (var probe = new JourneyDbContext(JourneyDbContext.OptionsFor(dbPath)))
        {
            pending = (await probe.Database.GetPendingMigrationsAsync(ct)).ToList();
        }

        string? backup = null;
        if (pending.Count > 0)
        {
            backup = BackupDatabase(dbPath, DateTime.Now);
        }

        await using var db = new JourneyDbContext(JourneyDbContext.OptionsFor(dbPath));
        await db.Database.MigrateAsync(ct);
        return new LibraryOpenResult(root, Created: false, backup, pending);
    }

    /// <summary>Copies journey.db to journey.db.bak-&lt;timestamp&gt; next to it. Returns the backup path.</summary>
    public static string BackupDatabase(string dbPath, DateTime now)
    {
        var backup = $"{dbPath}.bak-{now:yyyyMMdd-HHmmss}";
        var n = 1;
        while (File.Exists(backup))
        {
            backup = $"{dbPath}.bak-{now:yyyyMMdd-HHmmss}-{n++}";
        }

        File.Copy(dbPath, backup);
        return backup;
    }

    private static string NormalizeRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
        {
            throw new LibraryException("Please choose a full folder location (for example, one inside Documents).");
        }

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
    }
}
