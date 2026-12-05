using Journey.Core.Domain;
using Journey.Core.Library;
using Journey.Data;
using Journey.Ingest.Import;
using Journey.Ingest.Letters;
using Microsoft.EntityFrameworkCore;

namespace Journey.Ingest.Tests;

public class HtmlToMarkdownTests
{
    [Fact]
    public void Keeps_paragraphs_breaks_links_and_inline_images_and_drops_the_rest()
    {
        var md = HtmlToMarkdown.Convert(TestEmails.Html);

        Assert.Equal(
            "Hola familia!\n\n" +
            "It rained so hard we taught standing on chairs \\* 2.\n\n" +
            "![The street](cid:photo1@test)\n\n" +
            "Read [the talk](https://example.org/talk).\n" +
            "Love,\n" +
            "Test Person",
            md);
    }

    [Theory]
    [InlineData("<p>One</p><p>Two</p>", "One\n\nTwo")]
    [InlineData("<ul><li>Tacos</li><li>Tamales</li></ul>", "- Tacos\n- Tamales")]
    [InlineData("<p>See <a href=\"https://example.org\">https://example.org</a></p>", "See https://example.org")]
    [InlineData("<p>Click <a href=\"javascript:alert(1)\">here</a></p>", "Click here")]
    [InlineData("<p>A&nbsp;&amp;&nbsp;B</p><script>alert(1)</script>", "A & B")]
    [InlineData("<p>x</p><blockquote type=\"cite\"><p>old</p></blockquote>", "x")]
    public void Converts_common_shapes(string html, string expected) =>
        Assert.Equal(expected, HtmlToMarkdown.Convert(html));

    [Fact]
    public void Flowed_plain_text_is_unwrapped()
    {
        var md = HtmlToMarkdown.FromPlainText("This line is soft \r\nwrapped.\r\n\r\nNext paragraph.\r\n", flowed: true, deleteSpace: false);
        Assert.Equal("This line is soft wrapped.\n\nNext paragraph.", md);
    }
}

public sealed class LetterImportTests : IDisposable
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private readonly TempDir _tmp = new();
    private readonly string _root;
    private readonly JourneyCalendar _calendar = new(new DateOnly(2026, 1, 5), "America/Denver");

    public LetterImportTests()
    {
        _root = Path.Combine(_tmp.Path, "Lib");
        LibraryService.CreateAsync(_root, new JourneyInfo
        {
            TemplateKey = "mission",
            PersonName = "Test Person",
            JourneyName = "Test Journey",
            StartDate = _calendar.StartDate,
            TimeZoneId = "America/Denver",
        }).GetAwaiter().GetResult();
    }

    public void Dispose() => _tmp.Dispose();

    private JourneyDbContext Db() => new(JourneyDbContext.OptionsFor(LibraryLayout.DatabasePath(_root)));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_email_becomes_a_letter_with_its_photos_in_place()
    {
        await using (var seed = Db())
        {
            seed.Chapters.Add(new Chapter { Kind = ChapterKind.Transfer, Number = 2, Name = "Transfer 2", StartDate = new(2026, 2, 16), EndDate = new(2026, 3, 29) });
            await seed.SaveChangesAsync(Ct);
        }

        var eml = Path.Combine(_tmp.Path, "week 11.eml");
        TestEmails.WriteLetter(eml, Fixture("sample-gps.jpg"), Fixture("sample-nometa.jpg"));
        var emlHash = await MediaImporter.HashAsync(eml, Ct);

        await using var db = Db();
        var outcome = await LetterImporter.ImportEmlAsync(db, _root, eml, _calendar, Ct);

        Assert.Equal(ImportOutcomeKind.Imported, outcome.Kind);
        Assert.Contains("1 attachment", outcome.Message); // the PDF
        Assert.Equal(2, outcome.NewMediaIds.Count);

        var letter = await db.Letters.Include(l => l.Media).SingleAsync(Ct);
        Assert.Equal("Rain and tamales", letter.Title); // "Re:" dropped
        Assert.Equal(new DateOnly(2026, 3, 16), letter.PDayDate); // Denver local date, not UTC (already the 17th)
        Assert.Equal(11, letter.WeekNumber);
        Assert.Null(letter.ChapterId); // automatic: follows the transfer dates
        Assert.Equal("Transfer 2", ChapterLookup.Covering(await db.Chapters.ToListAsync(Ct), letter.PDayDate)!.Name);
        Assert.Equal(Visibility.Family, letter.Visibility);
        Assert.Equal("letters/2026/week 11.eml", letter.SourceRelativePath);
        Assert.Equal(emlHash, await MediaImporter.HashAsync(LibraryLayout.ToAbsolute(_root, letter.SourceRelativePath!), Ct));
        Assert.Equal(emlHash, letter.SourceSha256);

        var media = await db.MediaItems.ToListAsync(Ct);
        Assert.All(media, m => Assert.Equal(MediaSource.Letter, m.Source));
        var street = media.Single(m => m.OriginalFileName == "sample-gps.jpg");
        var fence = media.Single(m => m.OriginalFileName == "fence.jpg");
        Assert.Equal(new DateTime(2026, 3, 17, 1, 30, 0, DateTimeKind.Utc), fence.TakenAtUtc); // no EXIF date → the email's

        Assert.Equal([street.Id], MediaReferences.Ids(letter.BodyMarkdown));
        Assert.Contains($"![The street](media:{street.Id:D})", letter.BodyMarkdown);
        Assert.StartsWith("Hola familia!", letter.BodyMarkdown);
        Assert.DoesNotContain("old reply text", letter.BodyMarkdown);
        Assert.DoesNotContain("cid:", letter.BodyMarkdown);

        var roles = letter.Media.OrderBy(m => m.SortOrder).Select(m => (m.MediaItemId, m.Role)).ToList();
        Assert.Equal([(street.Id, LetterMediaRole.Inline), (fence.Id, LetterMediaRole.Gallery)], roles);

        // The same email again (even renamed) opens the existing letter.
        var again = Path.Combine(_tmp.Path, "copy.eml");
        File.Copy(eml, again);
        await using var db2 = Db();
        var second = await LetterImporter.ImportEmlAsync(db2, _root, again, _calendar, Ct);
        Assert.Equal(ImportOutcomeKind.Duplicate, second.Kind);
        Assert.Equal(letter.Id, second.LetterId);
        Assert.Equal(1, await db2.Letters.CountAsync(Ct));
    }

    [Fact]
    public async Task A_plain_text_email_works_and_a_non_email_fails_plainly()
    {
        var eml = Path.Combine(_tmp.Path, "plain.eml");
        TestEmails.WritePlain(eml, "Short week.\n\nLove you all.");

        await using var db = Db();
        var outcome = await LetterImporter.ImportEmlAsync(db, _root, eml, _calendar, Ct);
        Assert.Equal(ImportOutcomeKind.Imported, outcome.Kind);
        var letter = await db.Letters.SingleAsync(Ct);
        Assert.Equal("Plain week", letter.Title);
        Assert.Equal("Short week.\n\nLove you all.", letter.BodyMarkdown);
        Assert.Equal(12, letter.WeekNumber);
        Assert.Null(letter.ChapterId);

        var junk = Path.Combine(_tmp.Path, "junk.eml");
        await File.WriteAllBytesAsync(junk, [0, 1, 2, 3, 0xFF, 0xFE], Ct);
        var bad = await LetterImporter.ImportEmlAsync(db, _root, junk, _calendar, Ct);
        Assert.Equal(ImportOutcomeKind.Failed, bad.Kind);
        Assert.Contains("couldn't be read as an email", bad.Message);
    }
}
