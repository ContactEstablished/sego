using System.Globalization;
using Journey.Core.Domain;
using Journey.Core.Site;
using Journey.Core.Templates;

namespace Journey.Core.Tests;

public class HomeTests
{
    private static readonly TemplateCatalog Templates = new();
    private static readonly DateOnly Start = new(2026, 1, 5);
    private static readonly DateOnly Today = new(2026, 4, 15); // a Wednesday

    private static MediaItem Photo(Visibility v, int month, int day) =>
        HallmarkRulesTests.Media(v, taken: new DateTime(2026, month, day, 12, 0, 0, DateTimeKind.Utc));

    private static SiteInput World()
    {
        var alpha = new Person { DisplayName = "Companion Alpha" };
        var bravo = new Person { DisplayName = "Companion Bravo", HideNameInPublic = true };
        var north = new Area { Name = "North" };
        var south = new Area { Name = "South" };
        var training = new Chapter { Kind = ChapterKind.Training, Name = "Training", StartDate = Start }; // open-ended, as often
        var call = new Chapter { Kind = ChapterKind.Call, Name = "The call", StartDate = new(2025, 10, 1), EndDate = Start.AddDays(-1) };
        var t1 = new Chapter { Kind = ChapterKind.Transfer, Number = 1, Name = "Transfer 1", StartDate = new(2026, 2, 16), EndDate = new(2026, 3, 29), AreaId = north.Id };
        var t2 = new Chapter { Kind = ChapterKind.Transfer, Number = 2, Name = "Transfer 2", StartDate = new(2026, 3, 30), EndDate = new(2026, 5, 10), AreaId = south.Id };
        var t3 = new Chapter { Kind = ChapterKind.Transfer, Number = 3, Name = "Transfer 3", StartDate = new(2026, 5, 11), EndDate = new(2026, 6, 21) };
        t1.People.Add(new ChapterPerson { ChapterId = t1.Id, PersonId = alpha.Id, Role = ChapterPersonRole.Trainer });
        t2.People.Add(new ChapterPerson { ChapterId = t2.Id, PersonId = bravo.Id, Role = ChapterPersonRole.Companion });

        var early = new Letter
        {
            WeekNumber = 13, PDayDate = new(2026, 3, 30), Title = "New area", Visibility = Visibility.Public,
            BodyMarkdown = "Hola familia!\n\nWe moved to a new area this week and the rain hasn't stopped.\n\nLove you.",
        };
        var latest = new Letter
        {
            WeekNumber = 15, PDayDate = new(2026, 4, 13), Title = "Family only", Visibility = Visibility.Family,
            BodyMarkdown = "A long first paragraph that is clearly not a greeting because it goes on and on.\n\nMore.",
        };
        var baptism = new Hallmark { Type = "baptism", Date = new(2026, 3, 21), Title = "A baptism", Starred = true, Visibility = Visibility.Family, ChapterId = t1.Id };
        var transfer = new Hallmark { Type = "transfer", Date = new(2026, 3, 30), Title = "Moved south", Visibility = Visibility.Public, ChapterId = t2.Id };

        var journey = new JourneyInfo
        {
            TemplateKey = "mission", PersonName = "Test Person", JourneyName = "Test Journey",
            StartDate = Start, PlannedEndDate = Start.AddMonths(24).AddDays(-1), TimeZoneId = "UTC",
        };
        return new SiteInput(journey, Templates.Find("mission"), [call, training, t1, t2, t3], [alpha, bravo], [early, latest],
            [baptism, transfer],
            [
                Photo(Visibility.Public, 4, 12), Photo(Visibility.Family, 4, 10), Photo(Visibility.Public, 3, 1),
                Photo(Visibility.Private, 4, 11), Photo(Visibility.Public, 4, 20), // after today: not shown yet
            ],
            [north, south]);
    }

    [Fact]
    public void Family_home_shows_the_latest_letter_where_they_are_and_progress()
    {
        var home = new SiteBuilder(World(), Edition.Family, Today).Home();

        Assert.Equal("15", home.Latest!.Summary.Key);
        Assert.Null(home.Latest.Greeting); // a long first paragraph isn't a greeting

        Assert.Equal("Transfer 2", home.Now!.Chapter.Name);
        Assert.Equal("South", home.Now.Area!.Name);
        Assert.Equal(15, home.Now.Week);
        Assert.Equal(new DateOnly(2026, 4, 20), home.Now.NextEntryDay); // the template's Monday
        Assert.Equal("Companion Bravo", Assert.Single(home.Now.Chapter.People).Name);

        var p = home.Progress;
        Assert.Equal(["Training", "Transfer 1", "Transfer 2", "Transfer 3"], p.Chapters.Take(4).Select(c => c.Name));
        Assert.Equal([ProgressState.Past, ProgressState.Past, ProgressState.Current, ProgressState.Future], p.Chapters.Take(4).Select(c => c.State));

        // The rest of the journey, at the template's 6 weeks, numbered on from the last one, up to the planned end.
        var planned = p.Chapters.Skip(4).ToList();
        Assert.All(planned, c => Assert.True(c.Planned && c.State == ProgressState.Future && c.Id == Guid.Empty));
        Assert.Equal(("Transfer 4", new DateOnly(2026, 6, 22)), (planned[0].Name, planned[0].StartDate));
        Assert.Equal(new DateOnly(2028, 1, 4), planned[^1].EndDate);
        Assert.Equal(14, planned.Count); // 562 days: 13 full ones and a short last one
        Assert.Equal(1, p.Chapters[1].StarredHallmarks);
        Assert.Equal(1, p.Chapters[2].OtherHallmarks);
        Assert.Equal(3, p.MonthsIn);
        Assert.Equal(24, p.MonthsTotal);
        Assert.Equal(2, p.Marks.Count);

        Assert.Equal(new SiteStats(MonthsIn: 3, Chapters: 2, Areas: 2, Companions: 2, StarredHallmarks: 1, Letters: 2, Photos: 4), home.Stats);

        // The week up to the latest P-day (Apr 13): Apr 12 and Apr 10, newest first. Private and future ones never.
        Assert.Equal(new DateOnly(2026, 4, 13), home.PhotosTo);
        Assert.Equal(new DateOnly(2026, 4, 7), home.PhotosFrom);
        Assert.Equal([12, 10], home.Photos.Select(m => m.TakenAtLocal!.Value.Day));
        Assert.Equal(["A baptism", "Moved south"], home.Hallmarks.Select(h => h.Title));
    }

    [Fact]
    public void Public_home_drops_family_items_and_hidden_names()
    {
        var home = new SiteBuilder(World(), Edition.Public, Today).Home();

        Assert.Equal("13", home.Latest!.Summary.Key);
        Assert.Equal("Hola familia!", home.Latest.Greeting);
        Assert.StartsWith("We moved to a new area", home.Latest.Teaser);
        Assert.Equal("South", home.Latest.Area!.Name);
        Assert.Empty(home.Now!.Chapter.People);
        Assert.Equal(1, home.Stats.Companions);
        Assert.Equal(0, home.Stats.StarredHallmarks);
        Assert.Equal(0, home.Progress.Chapters[1].StarredHallmarks);
        Assert.Equal(["Moved south"], home.Hallmarks.Select(h => h.Title));
        Assert.Equal([12], home.Photos.Select(m => m.TakenAtLocal!.Value.Day));
    }

    [Fact]
    public void Before_the_start_there_is_no_current_chapter()
    {
        var home = new SiteBuilder(World(), Edition.Family, new DateOnly(2025, 12, 1)).Home();

        Assert.Null(home.Now);
        Assert.Equal(0, home.Progress.MonthsIn);
        Assert.All(home.Progress.Chapters, c => Assert.Equal(ProgressState.Future, c.State));
        Assert.Empty(home.Photos);
    }

    [Theory]
    [InlineData("2026-01-05", "2026-04-15", false, 3)]
    [InlineData("2026-01-05", "2026-04-04", false, 2)]
    [InlineData("2026-01-05", "2028-01-04", true, 24)]
    [InlineData("2026-01-05", "2025-12-01", false, 0)]
    public void Counts_whole_months(string from, string to, bool roundUp, int expected) =>
        Assert.Equal(expected, SiteBuilder.MonthsBetween(DateOnly.Parse(from, CultureInfo.InvariantCulture), DateOnly.Parse(to, CultureInfo.InvariantCulture), roundUp));
}
