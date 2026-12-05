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
    IReadOnlyList<SitePerson> People);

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
    DateOnly? NextExpected);

/// <summary>Everything the site builder needs, loaded by the caller (API or exporter).</summary>
public sealed record SiteInput(
    JourneyInfo Journey,
    Templates.JourneyTemplate? Template,
    IReadOnlyList<Chapter> Chapters,
    IReadOnlyList<Person> People,
    IReadOnlyList<Letter> Letters,
    IReadOnlyList<Hallmark> Hallmarks,
    IReadOnlyList<MediaItem> Media);
