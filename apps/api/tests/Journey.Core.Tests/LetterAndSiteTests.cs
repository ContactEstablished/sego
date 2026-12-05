using Journey.Core.Domain;
using Journey.Core.Site;
using Journey.Core.Templates;

namespace Journey.Core.Tests;

public class ChapterLookupTests
{
    [Fact]
    public void Picks_the_transfer_covering_the_date_over_an_open_ended_pre_chapter()
    {
        var training = new Chapter { Kind = ChapterKind.Training, Name = "Training", StartDate = new(2026, 1, 1) };
        var t1 = new Chapter { Kind = ChapterKind.Transfer, Number = 1, Name = "Transfer 1", StartDate = new(2026, 2, 1), EndDate = new(2026, 3, 14) };
        var t2 = new Chapter { Kind = ChapterKind.Transfer, Number = 2, Name = "Transfer 2", StartDate = new(2026, 3, 15), EndDate = new(2026, 4, 25) };
        Chapter[] all = [training, t1, t2];

        Assert.Same(training, ChapterLookup.Covering(all, new(2026, 1, 20)));
        Assert.Same(t1, ChapterLookup.Covering(all, new(2026, 3, 14)));
        Assert.Same(t2, ChapterLookup.Covering(all, new(2026, 3, 15)));
        Assert.Same(training, ChapterLookup.Covering(all, new(2026, 6, 1))); // only the open-ended one covers it
        Assert.Null(ChapterLookup.Covering(all, new(2025, 12, 31)));
    }
}

public class MediaReferencesTests
{
    private static readonly Guid A = Guid.Parse("01938a8e-0000-7000-8000-00000000000a");
    private static readonly Guid B = Guid.Parse("01938a8e-0000-7000-8000-00000000000b");

    [Fact]
    public void Finds_strips_and_rewrites_photo_references()
    {
        var body = $"Hello!\n\n{MediaReferences.Token(A, "The [street]")}\n\nMore text.\n\n![x](media:{B:N})";

        Assert.Equal([A, B], MediaReferences.Ids(body));
        Assert.Contains("![The (street)](media:", body);

        var onlyA = MediaReferences.KeepOnly(body, new HashSet<Guid> { A });
        Assert.Equal([A], MediaReferences.Ids(onlyA));
        Assert.DoesNotContain(B.ToString("N"), onlyA);
    }

    [Fact]
    public void Excerpts_and_reading_time_ignore_photos_and_markup()
    {
        var body = $"# Hola familia!\n\n{MediaReferences.Token(A)}\n\nWe taught **standing on chairs** and [laughed](https://example.org).";
        Assert.Equal("Hola familia! We taught standing on chairs and laughed.", MediaReferences.PlainText(body));
        Assert.Equal(1, MediaReferences.ReadMinutes(body));
        Assert.Equal(5, MediaReferences.ReadMinutes(string.Join(' ', Enumerable.Repeat("word", 1000))));

        var excerpt = MediaReferences.Excerpt(string.Join(' ', Enumerable.Repeat("rain", 100)), 30);
        Assert.EndsWith("…", excerpt);
        Assert.True(excerpt.Length <= 31);
    }
}

public class HallmarkRulesTests
{
    private static readonly TemplateCatalog Templates = new();
    private static HallmarkTypeDefinition Type(string key) => Templates.Find("mission")!.HallmarkTypes.Single(t => t.Key == key);

    [Fact]
    public void Baptism_starts_starred_and_family_only()
    {
        Assert.Equal((true, Visibility.Family), HallmarkRules.Defaults(Type("baptism")));
        Assert.Equal((false, Visibility.Family), HallmarkRules.Defaults(Type("zone-conference")));
        Assert.Equal((false, Visibility.Family), HallmarkRules.Defaults(null));
    }

    [Fact]
    public void Linking_media_to_a_baptism_lowers_public_to_family_and_never_loosens_private()
    {
        var pub = Media(Visibility.Public);
        var fam = Media(Visibility.Family);
        var priv = Media(Visibility.Private);

        var changed = HallmarkRules.ApplyMediaPrivacy(Type("baptism"), [pub, fam, priv]);

        Assert.Equal(1, changed);
        Assert.Equal(Visibility.Family, pub.Visibility);
        Assert.Equal(Visibility.Family, fam.Visibility);
        Assert.Equal(Visibility.Private, priv.Visibility);

        var other = Media(Visibility.Public);
        Assert.Equal(0, HallmarkRules.ApplyMediaPrivacy(Type("zone-conference"), [other]));
        Assert.Equal(Visibility.Public, other.Visibility);
    }

    [Fact]
    public void Custom_label_wins_over_the_type_label()
    {
        Assert.Equal("Baptism", HallmarkRules.Label(Type("baptism"), null));
        Assert.Equal("First snow", HallmarkRules.Label(Type("custom"), "  First snow "));
    }

    internal static MediaItem Media(Visibility v, MediaKind kind = MediaKind.Photo, DateTime? taken = null, bool hidden = false) => new()
    {
        Sha256 = Guid.NewGuid().ToString("N"),
        RelativePath = "originals/x.jpg",
        OriginalFileName = "x.jpg",
        MimeType = "image/jpeg",
        Kind = kind,
        Visibility = v,
        Hidden = hidden,
        TakenAtUtc = taken ?? new DateTime(2026, 3, 18, 18, 0, 0, DateTimeKind.Utc),
        TakenOffsetMinutes = -360,
    };
}

public class SiteBuilderTests
{
    private static readonly TemplateCatalog Templates = new();
    private static readonly DateOnly Start = new(2026, 1, 5);

    private sealed record World(SiteInput Input, Letter Letter, Letter Secret, Hallmark Baptism, MediaItem Public, MediaItem Family, MediaItem Private, MediaItem Hidden, MediaItem Loose, Person Shy);

    private static World Build()
    {
        var shy = new Person { DisplayName = "Shy Companion", HideNameInPublic = true };
        var open = new Person { DisplayName = "Open Companion" };
        var t1 = new Chapter { Kind = ChapterKind.Transfer, Number = 1, Name = "Transfer 1", StartDate = Start, EndDate = Start.AddDays(41) };
        t1.People.Add(new ChapterPerson { ChapterId = t1.Id, PersonId = shy.Id, Role = ChapterPersonRole.Trainer });
        t1.People.Add(new ChapterPerson { ChapterId = t1.Id, PersonId = open.Id, Role = ChapterPersonRole.Companion });

        var pub = HallmarkRulesTests.Media(Visibility.Public);
        var fam = HallmarkRulesTests.Media(Visibility.Family);
        var priv = HallmarkRulesTests.Media(Visibility.Private);
        var hidden = HallmarkRulesTests.Media(Visibility.Public, hidden: true);
        var loose = HallmarkRulesTests.Media(Visibility.Public, taken: new DateTime(2026, 3, 20, 20, 0, 0, DateTimeKind.Utc));
        loose.Caption = "Painting the school fence";

        var letter = new Letter
        {
            WeekNumber = 11, PDayDate = new(2026, 3, 16), Title = "Rain and tamales", Visibility = Visibility.Public,
            BodyMarkdown = $"Hola!\n\n{MediaReferences.Token(pub.Id)}\n\n{MediaReferences.Token(fam.Id)}\n\n{MediaReferences.Token(priv.Id)}\n\nLove you.",
        };
        letter.Media.Add(new LetterMedia { MediaItemId = pub.Id, SortOrder = 0, Role = LetterMediaRole.Inline });
        letter.Media.Add(new LetterMedia { MediaItemId = fam.Id, SortOrder = 1, Role = LetterMediaRole.Inline });
        letter.Media.Add(new LetterMedia { MediaItemId = priv.Id, SortOrder = 2, Role = LetterMediaRole.Inline });
        letter.Media.Add(new LetterMedia { MediaItemId = hidden.Id, SortOrder = 3, Role = LetterMediaRole.Gallery });
        var second = new Letter { WeekNumber = 11, PDayDate = new(2026, 3, 19), Title = "A second one", Visibility = Visibility.Public };
        var secret = new Letter { WeekNumber = 12, PDayDate = new(2026, 3, 23), Title = "Private", Visibility = Visibility.Private };

        var baptism = new Hallmark { Type = "baptism", Date = new(2026, 3, 14), Title = "A baptism", Starred = true, Visibility = Visibility.Family, LetterId = letter.Id };
        baptism.Media.Add(new HallmarkMedia { MediaItemId = fam.Id });

        var journey = new JourneyInfo
        {
            TemplateKey = "mission", PersonName = "Test Person", JourneyName = "Test Journey",
            StartDate = Start, PlannedEndDate = Start.AddMonths(24), TimeZoneId = "America/Denver",
        };
        var input = new SiteInput(journey, Templates.Find("mission"), [t1], [shy, open], [letter, second, secret], [baptism],
            [pub, fam, priv, hidden, loose]);
        return new World(input, letter, secret, baptism, pub, fam, priv, hidden, loose, shy);
    }

    [Fact]
    public void Family_edition_shows_family_items_but_never_private_or_hidden()
    {
        var w = Build();
        var site = new SiteBuilder(w.Input, Edition.Family, new DateOnly(2026, 3, 25));

        var timeline = site.Timeline();
        Assert.Equal(["11-2", "11"], timeline.Letters.Select(l => l.Key));
        Assert.Single(timeline.Hallmarks);
        Assert.Equal("Baptism", timeline.Hallmarks[0].Label);
        Assert.Equal("11", timeline.Hallmarks[0].LetterKey);
        Assert.Equal(["Shy Companion", "Open Companion"], timeline.Chapters[0].People.Select(p => p.Name));

        // The loose photo isn't in a letter or hallmark, so it gets its own day (local date in its own offset).
        var day = Assert.Single(timeline.PhotoDays);
        Assert.Equal(new DateOnly(2026, 3, 20), day.Date);
        Assert.Equal("Painting the school fence", day.Title);

        var letter = site.Letter("11")!;
        Assert.Equal(2, letter.Summary.Photos);
        Assert.Equal([w.Public.Id, w.Family.Id], letter.Media.Select(m => m.Id));
        Assert.DoesNotContain(w.Private.Id.ToString("D"), letter.BodyMarkdown);
        Assert.Contains(w.Family.Id.ToString("D"), letter.BodyMarkdown);
        Assert.Single(letter.Hallmarks);
        Assert.Null(letter.Previous);
        Assert.Equal("11-2", letter.Next!.Key);
        Assert.Null(site.Letter("12")); // private letter
    }

    [Fact]
    public void Public_edition_drops_family_items_and_names_that_asked_to_be_hidden()
    {
        var w = Build();
        var site = new SiteBuilder(w.Input, Edition.Public, new DateOnly(2026, 3, 25));

        var timeline = site.Timeline();
        Assert.Empty(timeline.Hallmarks); // the baptism is Family-only
        Assert.Equal(["Open Companion"], timeline.Chapters[0].People.Select(p => p.Name));

        var letter = site.Letter("11")!;
        Assert.Equal([w.Public.Id], letter.Media.Select(m => m.Id));
        Assert.DoesNotContain(w.Family.Id.ToString("D"), letter.BodyMarkdown);
        Assert.Empty(letter.Hallmarks);
        Assert.Equal(1, letter.Summary.Photos);
    }

    [Fact]
    public void Halfway_point_appears_once_it_has_passed_and_the_latest_letter_expects_the_next()
    {
        var w = Build();
        var early = new SiteBuilder(w.Input, Edition.Family, new DateOnly(2026, 3, 20));
        Assert.DoesNotContain(early.Timeline().Hallmarks, h => h.Computed);
        Assert.Equal(new DateOnly(2026, 3, 26), early.Letter("11-2")!.NextExpected);

        var later = new SiteBuilder(w.Input, Edition.Public, new DateOnly(2027, 2, 1));
        var halfway = Assert.Single(later.Timeline().Hallmarks, h => h.Computed);
        Assert.Equal(new DateOnly(2027, 1, 5), halfway.Date); // 730 days → day 365
        Assert.Null(later.Letter("11-2")!.NextExpected); // that P-day has long passed
    }
}
