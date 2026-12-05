using Journey.Core.Domain;

namespace Journey.Core.Site;

// What the follower site reads (in-app preview now, exported data in Phase 4). Everything here has
// already been through EditionFilter: nothing Private, nothing hidden, no names that asked not to be shown.

public sealed record SiteJourney(
    string TemplateKey, string? PersonTitle, string PersonName, string JourneyName, string? SiteTitle,
    string? MainCity, string? HomeCity, DateOnly StartDate, DateOnly? PlannedEndDate, string TimeZoneId,
    Edition Edition);

public sealed record SitePerson(string Name, ChapterPersonRole Role);

public sealed record SiteChapter(
    Guid Id, ChapterKind Kind, int? Number, string Name, DateOnly StartDate, DateOnly? EndDate,
    IReadOnlyList<SitePerson> People, Guid? AreaId = null, string? PlaceName = null);

/// <summary>An area named on a letter page, linking to the map.</summary>
public sealed record SiteAreaRef(Guid Id, string Name);

public sealed record SiteMedia(
    Guid Id, MediaKind Kind, int? Width, int? Height, string? Caption, DateTime? TakenAtLocal, long? DurationMs);

/// <summary>A letter in a list. <see cref="Key"/> is the week number, or "41-2" for a second letter that week.</summary>
public sealed record SiteLetterSummary(
    string Key, int Week, DateOnly PDayDate, string Title, string Excerpt, Guid? ChapterId,
    int Photos, int Videos, int VoiceNotes, int ReadMinutes, Visibility Visibility, SiteMedia? Cover);

public sealed record SiteHallmark(
    Guid Id, string Type, string Label, DateOnly Date, string Title, string? Description, bool Starred,
    Visibility Visibility, Guid? ChapterId, string? LetterKey, int Photos, int Videos,
    IReadOnlyList<SiteMedia> Media, bool Computed);

/// <summary>Photos from one day that aren't already in a letter or a hallmark.</summary>
public sealed record SitePhotoDay(
    DateOnly Date, Guid? ChapterId, string? Title, int Photos, int Videos, IReadOnlyList<SiteMedia> Media);

public sealed record SiteTimeline(
    SiteJourney Journey,
    IReadOnlyList<SiteChapter> Chapters,
    IReadOnlyList<SiteLetterSummary> Letters,
    IReadOnlyList<SiteHallmark> Hallmarks,
    IReadOnlyList<SitePhotoDay> PhotoDays);

public sealed record SiteLetterLink(string Key, int Week, DateOnly PDayDate, string Title);

/// <summary>
/// One letter page. <see cref="Media"/> holds every item the body references plus the attachments,
/// in attachment order; <see cref="BodyMarkdown"/> only references items in it.
/// </summary>
public sealed record SiteLetter(
    SiteJourney Journey,
    SiteLetterSummary Summary,
    string BodyMarkdown,
    IReadOnlyList<SiteMedia> Media,
    IReadOnlyList<Guid> InlineIds,
    IReadOnlyList<SiteHallmark> Hallmarks,
    SiteChapter? Chapter,
    SiteLetterLink? Previous,
    SiteLetterLink? Next,
    DateOnly? NextExpected,
    SiteAreaRef? Area = null);

/// <summary>Everything the site builder needs, loaded by the caller (API or exporter).</summary>
public sealed record SiteInput(
    JourneyInfo Journey,
    Templates.JourneyTemplate? Template,
    IReadOnlyList<Chapter> Chapters,
    IReadOnlyList<Person> People,
    IReadOnlyList<Letter> Letters,
    IReadOnlyList<Hallmark> Hallmarks,
    IReadOnlyList<MediaItem> Media,
    IReadOnlyList<Area>? Areas = null,
    IReadOnlyList<MapFile>? Maps = null);

// ---- Map page (ARCHITECTURE.md §8). Coordinates are already coarsened by GeoPrivacy. ----

/// <summary>An offline map extract; the data source turns <see cref="Id"/> into a URL.</summary>
public sealed record SiteMapFile(Guid Id, MapFileKind Kind, double MinLon, double MinLat, double MaxLon, double MaxLat, int MaxZoom);

/// <summary>Items placed in an area (no GPS) counted per chapter, instead of being pinned.</summary>
public sealed record SiteAreaCount(Guid? ChapterId, int Photos, int Videos);

public sealed record SiteArea(
    Guid Id, string Name, string Color, string PolygonGeoJson, double Lat, double Lon,
    IReadOnlyList<Guid> ChapterIds, IReadOnlyList<SiteAreaCount> Counts);

/// <summary>Photos with a real location, grouped by ~1 km cell and chapter.</summary>
public sealed record SitePhotoCluster(double Lat, double Lon, Guid? ChapterId, int Photos, int Videos, SiteMedia Cover);

public sealed record SiteMapHallmark(
    Guid Id, string Label, string Title, DateOnly Date, double Lat, double Lon, Guid? ChapterId,
    string? LetterKey, int Photos, Visibility Visibility, string? AreaName);

public sealed record SiteMapLetter(string Key, int Week, string Title, DateOnly PDayDate, Guid? ChapterId, Guid AreaId);

/// <summary>"home", "place" (a chapter's named place, e.g. the training centre), "city" or "return".</summary>
public sealed record SiteRoutePoint(string Kind, string Name, double Lat, double Lon, DateOnly? Date, Guid? ChapterId, bool Planned);

public sealed record SiteChapterStat(Guid ChapterId, int Photos, int Letters, int StarredHallmarks);

public sealed record SiteMap(
    SiteJourney Journey,
    IReadOnlyList<SiteChapter> Chapters,
    IReadOnlyList<SiteChapterStat> ChapterStats,
    IReadOnlyList<SiteArea> Areas,
    IReadOnlyList<SitePhotoCluster> Photos,
    IReadOnlyList<SiteMapHallmark> Hallmarks,
    IReadOnlyList<SiteMapLetter> Letters,
    IReadOnlyList<SiteRoutePoint> Route,
    SiteMapFile? City,
    SiteMapFile? Overview,
    double? CityLat,
    double? CityLon);

// ---- "This week" home page (PRODUCT_SPEC.md §5, site 1). ----

/// <summary>The latest letter, split into its greeting ("Hola familia!") and a short teaser.</summary>
public sealed record SiteHomeLetter(SiteLetterSummary Summary, string? Greeting, string Teaser, SiteAreaRef? Area, string? ChapterName);

/// <summary>Where they are today. <see cref="NextEntryDay"/> is the next P-day (template weekday), if still within the journey.</summary>
public sealed record SiteNow(
    SiteChapter Chapter, SiteAreaRef? Area, int Week, DateOnly? NextEntryDay, int? ChapterCount);

public enum ProgressState { Past, Current, Future }

/// <summary>One bead/segment of the progress strip: the training stay or a numbered chapter. <see cref="Planned"/> ones aren't in the library yet (Id is empty).</summary>
public sealed record SiteProgressChapter(
    Guid Id, ChapterKind Kind, int? Number, string Name, DateOnly StartDate, DateOnly? EndDate, ProgressState State, int StarredHallmarks, int OtherHallmarks,
    bool Planned = false);

/// <summary>A hallmark above the strip: stars for starred ones, dots for the rest.</summary>
public sealed record SiteProgressMark(DateOnly Date, Guid? ChapterId, string Title, bool Starred);

public sealed record SiteProgress(
    DateOnly StartDate, DateOnly? EndDate, DateOnly Today, DateOnly? Halfway, int MonthsIn, int? MonthsTotal,
    IReadOnlyList<SiteProgressChapter> Chapters, IReadOnlyList<SiteProgressMark> Marks);

public sealed record SiteStats(
    int MonthsIn, int Chapters, int Areas, int Companions, int StarredHallmarks, int Letters, int Photos);

public sealed record SiteHome(
    SiteJourney Journey,
    DateOnly Today,
    SiteHomeLetter? Latest,
    SiteMedia? HeroPhoto,
    SiteNow? Now,
    SiteProgress Progress,
    SiteStats Stats,
    IReadOnlyList<SiteHallmark> Hallmarks,
    IReadOnlyList<SiteMedia> Photos,
    DateOnly? PhotosFrom,
    DateOnly? PhotosTo);
