using Journey.Core.Domain;
using Journey.Core.Library;
using Journey.Data;
using Microsoft.EntityFrameworkCore;

namespace Journey.Core.Tests;

public class LibraryServiceTests
{
    private static JourneyInfo SampleJourney() => new()
    {
        TemplateKey = "mission",
        PersonName = "Test Person",
        JourneyName = "Test Journey",
        StartDate = new DateOnly(2026, 1, 5),
        TimeZoneId = "America/Denver",
    };

    [Fact]
    public async Task Create_lays_out_folders_and_database()
    {
        using var tmp = new TempDir();
        var root = Path.Combine(tmp.Path, "Lib");

        var result = await LibraryService.CreateAsync(root, SampleJourney(), TestContext.Current.CancellationToken);

        Assert.True(result.Created);
        Assert.NotEmpty(result.AppliedMigrations);
        foreach (var folder in LibraryLayout.Folders)
        {
            Assert.True(Directory.Exists(Path.Combine(root, folder)), folder);
        }

        await using var db = new JourneyDbContext(JourneyDbContext.OptionsFor(LibraryLayout.DatabasePath(root)));
        var journey = await db.Journeys.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("Test Person", journey.PersonName);
    }

    [Fact]
    public async Task Create_refuses_non_empty_folder()
    {
        using var tmp = new TempDir();
        await File.WriteAllTextAsync(Path.Combine(tmp.Path, "something.txt"), "x", TestContext.Current.CancellationToken);

        var ex = await Assert.ThrowsAsync<LibraryException>(() => LibraryService.CreateAsync(tmp.Path, SampleJourney(), TestContext.Current.CancellationToken));
        Assert.NotNull(ex.WhatToDo);
    }

    [Fact]
    public async Task Open_rejects_folder_without_database()
    {
        using var tmp = new TempDir();
        var ex = await Assert.ThrowsAsync<LibraryException>(() => LibraryService.OpenAsync(tmp.Path, TestContext.Current.CancellationToken));
        Assert.Contains("journey.db", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_up_to_date_library_takes_no_backup()
    {
        using var tmp = new TempDir();
        await LibraryService.CreateAsync(tmp.Path + "-lib", SampleJourney(), TestContext.Current.CancellationToken);
        var result = await LibraryService.OpenAsync(tmp.Path + "-lib", TestContext.Current.CancellationToken);
        Assert.Null(result.BackupPath);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(tmp.Path + "-lib", recursive: true);
    }

    [Fact]
    public async Task Open_backs_up_database_before_applying_pending_migrations()
    {
        using var tmp = new TempDir();
        var dbPath = LibraryLayout.DatabasePath(tmp.Path);

        // A database from an "older version": valid SQLite, but no migrations applied yet.
        await using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath};Pooling=False"))
        {
            await conn.OpenAsync(TestContext.Current.CancellationToken);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE Legacy (Id INTEGER PRIMARY KEY); INSERT INTO Legacy VALUES (1);";
            await cmd.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var result = await LibraryService.OpenAsync(tmp.Path, TestContext.Current.CancellationToken);

        Assert.NotNull(result.BackupPath);
        Assert.True(File.Exists(result.BackupPath));
        Assert.NotEmpty(result.AppliedMigrations);

        // The backup is the pre-migration file: it has the legacy table but no journey schema.
        await using var backup = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={result.BackupPath};Pooling=False;Mode=ReadOnly");
        await backup.OpenAsync(TestContext.Current.CancellationToken);
        await using var q = backup.CreateCommand();
        q.CommandText = "SELECT group_concat(name) FROM sqlite_master WHERE type='table'";
        var tables = (string?)await q.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        Assert.Equal("Legacy", tables);
    }

    [Fact]
    public void Backup_names_do_not_collide()
    {
        using var tmp = new TempDir();
        var db = Path.Combine(tmp.Path, "journey.db");
        File.WriteAllText(db, "x");
        var now = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Local);
        var a = LibraryService.BackupDatabase(db, now);
        var b = LibraryService.BackupDatabase(db, now);
        Assert.NotEqual(a, b);
        Assert.EndsWith("journey.db.bak-20261203-100000", a, StringComparison.Ordinal);
    }
}
