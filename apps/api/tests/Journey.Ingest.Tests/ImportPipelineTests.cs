using Journey.Core.Domain;
using Journey.Core.Library;
using Journey.Data;
using Journey.Ingest.Images;
using Journey.Ingest.Import;
using Microsoft.EntityFrameworkCore;

namespace Journey.Ingest.Tests;

public sealed class ImportPipelineTests : IDisposable
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private readonly TempDir _tmp = new();
    private readonly string _root;
    private readonly JourneyCalendar _calendar = new(new DateOnly(2025, 9, 1), "America/Mexico_City");

    public ImportPipelineTests()
    {
        _root = Path.Combine(_tmp.Path, "Lib");
        LibraryService.CreateAsync(_root, new JourneyInfo
        {
            TemplateKey = "mission",
            PersonName = "Test Person",
            JourneyName = "Test Journey",
            StartDate = _calendar.StartDate,
            TimeZoneId = "America/Mexico_City",
        }).GetAwaiter().GetResult();
    }

    public void Dispose() => _tmp.Dispose();

    private JourneyDbContext Db() => new(JourneyDbContext.OptionsFor(LibraryLayout.DatabasePath(_root)));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Imports_a_jpeg_into_originals_by_capture_month_and_leaves_the_source_alone()
    {
        var source = Fixture("sample-gps.jpg");
        var before = await MediaImporter.HashAsync(source, Ct);
        var sourceTime = File.GetLastWriteTimeUtc(source);

        await using var db = Db();
        var outcome = await MediaImporter.ImportFileAsync(db, _root, source, MediaSource.Inbox, _calendar, Ct);

        Assert.Equal(ImportOutcomeKind.Imported, outcome.Kind);
        var item = await db.MediaItems.SingleAsync(Ct);
        // 2025:11:02 09:41 +11:00 → local Sydney date, so it files under 2025/11.
        Assert.Equal("originals/2025/11/sample-gps.jpg", item.RelativePath);
        Assert.Equal(new DateTime(2025, 11, 1, 22, 41, 0, DateTimeKind.Utc), item.TakenAtUtc);
        Assert.Equal(660, item.TakenOffsetMinutes);
        Assert.Equal(LocationSource.Exif, item.LocationSource);
        Assert.Equal(-33.8568, item.Lat!.Value, 3);
        Assert.Equal(MediaKind.Photo, item.Kind);
        Assert.Equal(Visibility.Family, item.Visibility);
        Assert.Equal(before, item.Sha256);
        Assert.Equal(before, await MediaImporter.HashAsync(source, Ct));
        Assert.Equal(sourceTime, File.GetLastWriteTimeUtc(source));
        Assert.True(File.Exists(LibraryLayout.ToAbsolute(_root, item.RelativePath)));
    }

    [Fact]
    public async Task Same_content_twice_is_a_duplicate_even_under_another_name()
    {
        var copy = Path.Combine(_tmp.Path, "renamed.jpg");
        File.Copy(Fixture("sample-gps.jpg"), copy);

        await using var db = Db();
        var first = await MediaImporter.ImportFileAsync(db, _root, Fixture("sample-gps.jpg"), MediaSource.Inbox, _calendar, Ct);
        var second = await MediaImporter.ImportFileAsync(db, _root, copy, MediaSource.Inbox, _calendar, Ct);

        Assert.Equal(ImportOutcomeKind.Duplicate, second.Kind);
        Assert.Equal(first.MediaId, second.MediaId);
        Assert.Equal(1, await db.MediaItems.CountAsync(Ct));
        Assert.Single(Directory.GetFiles(Path.Combine(_root, "originals"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Different_files_with_the_same_name_both_keep_their_originals()
    {
        // Two different photos called IMG_0001.jpg in the same month.
        var a = Path.Combine(_tmp.Path, "a", "IMG_0001.jpg");
        var b = Path.Combine(_tmp.Path, "b", "IMG_0001.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(a)!);
        Directory.CreateDirectory(Path.GetDirectoryName(b)!);
        File.Copy(Fixture("sample-nometa.jpg"), a);
        File.Copy(Fixture("sample-nometa.jpg"), b);
        await File.AppendAllTextAsync(b, "x", Ct); // different bytes, still a decodable JPEG
        var when = new DateTime(2025, 10, 4, 18, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(a, when);
        File.SetLastWriteTimeUtc(b, when);

        await using var db = Db();
        Assert.Equal(ImportOutcomeKind.Imported, (await MediaImporter.ImportFileAsync(db, _root, a, MediaSource.Inbox, _calendar, Ct)).Kind);
        Assert.Equal(ImportOutcomeKind.Imported, (await MediaImporter.ImportFileAsync(db, _root, b, MediaSource.Inbox, _calendar, Ct)).Kind);

        var paths = await db.MediaItems.Select(m => m.RelativePath).OrderBy(p => p).ToListAsync(Ct);
        Assert.Equal(["originals/2025/10/IMG_0001 (2).jpg", "originals/2025/10/IMG_0001.jpg"], paths);
    }

    [Fact]
    public async Task A_photo_without_a_date_uses_the_file_time_in_the_journey_time_zone()
    {
        var file = Path.Combine(_tmp.Path, "nodate.jpg");
        File.Copy(Fixture("sample-nometa.jpg"), file);
        var modified = new DateTime(2025, 12, 1, 2, 30, 0, DateTimeKind.Utc); // 20:30 on Nov 30 in Mexico City
        File.SetLastWriteTimeUtc(file, modified);

        await using var db = Db();
        await MediaImporter.ImportFileAsync(db, _root, file, MediaSource.Inbox, _calendar, Ct);

        var item = await db.MediaItems.SingleAsync(Ct);
        Assert.Equal(modified, item.TakenAtUtc);
        Assert.Equal(-360, item.TakenOffsetMinutes);
        Assert.Equal("originals/2025/11/nodate.jpg", item.RelativePath);
        Assert.Equal(LocationSource.None, item.LocationSource);
        Assert.Null(item.Lat);
    }

    [Fact]
    public async Task Unsupported_files_are_skipped_with_a_plain_reason()
    {
        var file = Path.Combine(_tmp.Path, "notes.txt");
        await File.WriteAllTextAsync(file, "hello", Ct);

        await using var db = Db();
        var outcome = await MediaImporter.ImportFileAsync(db, _root, file, MediaSource.Inbox, _calendar, Ct);

        Assert.Equal(ImportOutcomeKind.Unsupported, outcome.Kind);
        Assert.Contains("notes.txt", outcome.Message, StringComparison.Ordinal);
        Assert.Equal(0, await db.MediaItems.CountAsync(Ct));
    }

    [Fact]
    public async Task Derived_images_are_upright_resized_and_have_no_gps()
    {
        await using var db = Db();
        var outcome = await MediaImporter.ImportFileAsync(db, _root, Fixture("sample-gps.jpg"), MediaSource.Inbox, _calendar, Ct);
        var item = await db.MediaItems.SingleAsync(m => m.Id == outcome.MediaId, Ct);

        var size = DerivedImages.Ensure(_root, item);

        // Stored 1600×1200 with Orientation 6 → upright portrait.
        Assert.Equal((1200, 1600), size);
        Assert.True(DerivedImages.Exists(_root, item.Id));
        using var thumb = new ImageMagick.MagickImage(DerivedImages.AbsolutePath(_root, item.Id, DerivedSize.Thumb));
        Assert.Equal(300u, thumb.Width);
        Assert.Equal(400u, thumb.Height);
        var meta = Metadata.MediaMetadataReader.Read(DerivedImages.AbsolutePath(_root, item.Id, DerivedSize.Web));
        Assert.Null(meta.Latitude);
        Assert.Null(DerivedImages.Ensure(_root, item)); // already there: nothing to do
    }

    [Fact]
    public async Task Heic_imports_and_gets_derived_images()
    {
        await using var db = Db();
        var outcome = await MediaImporter.ImportFileAsync(db, _root, Fixture("sample-gps.heic"), MediaSource.Inbox, _calendar, Ct);
        var item = await db.MediaItems.SingleAsync(m => m.Id == outcome.MediaId, Ct);

        Assert.Equal("image/heic", item.MimeType);
        Assert.Equal("originals/2026/03/sample-gps.heic", item.RelativePath);
        Assert.Equal((1200, 900), DerivedImages.Ensure(_root, item));
    }
}

public sealed class JourneyCalendarTests
{
    [Fact]
    public void Wall_clock_time_is_read_in_the_journey_zone()
    {
        var cal = new JourneyCalendar(new DateOnly(2026, 1, 5), "America/Denver");
        var (utc, offset) = cal.FromLocal(new DateTime(2026, 7, 4, 12, 0, 0));
        Assert.Equal(new DateTime(2026, 7, 4, 18, 0, 0, DateTimeKind.Utc), utc);
        Assert.Equal(-360, offset); // MDT

        (utc, offset) = cal.FromLocal(new DateTime(2026, 1, 10, 12, 0, 0));
        Assert.Equal(-420, offset); // MST
        Assert.Equal(new DateTime(2026, 1, 10, 19, 0, 0, DateTimeKind.Utc), utc);
    }

    [Theory]
    [InlineData("2026-01-05", 1)]
    [InlineData("2026-01-11", 1)]
    [InlineData("2026-01-12", 2)]
    [InlineData("2026-01-04", 0)]
    [InlineData("2025-12-29", 0)]
    [InlineData("2025-12-28", -1)]
    public void Weeks_count_from_the_start_date(string date, int week)
    {
        var cal = new JourneyCalendar(new DateOnly(2026, 1, 5), "UTC");
        Assert.Equal(week, cal.WeekNumber(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Unknown_time_zone_falls_back_to_utc()
    {
        var cal = new JourneyCalendar(new DateOnly(2026, 1, 5), "Not/AZone");
        Assert.Equal(TimeZoneInfo.Utc, cal.Zone);
    }
}
