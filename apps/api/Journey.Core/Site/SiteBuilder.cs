using System.Globalization;
using Journey.Core.Domain;
using Journey.Core.Templates;

namespace Journey.Core.Site;

/// <summary>
/// Turns library rows into the follower site's data for one edition. Pure: the caller loads the
/// rows (with Letter.Media, Hallmark.Media and Chapter.People included) and decides "today".
/// </summary>
public sealed partial class SiteBuilder
{
    private const string HalfwayType = "halfway";
    private const int PhotoDayPreview = 6;

    private readonly SiteInput _in;
    private readonly EditionFilter _filter;
    private readonly DateOnly _today;
    private readonly JourneyCalendar _calendar;
    private readonly Dictionary<Guid, MediaItem> _visibleMedia;
    private readonly List<(Letter Letter, string Key)> _letters;
    private readonly Dictionary<Guid, string> _letterKeys;
    private readonly List<Hallmark> _hallmarks;
    private readonly List<SiteChapter> _chapters;
    private readonly Dictionary<Guid, Area> _areas;

    public SiteBuilder(SiteInput input, Edition edition, DateOnly today)
    {
        _in = input;
        _filter = new EditionFilter(edition);
        _today = today;
        _calendar = new JourneyCalendar(input.Journey.StartDate, input.Journey.TimeZoneId);
        _visibleMedia = input.Media.Where(_filter.Shows).ToDictionary(m => m.Id);

        _letters = [];
        foreach (var week in input.Letters
                     .Where(l => _filter.Allows(l.Visibility))
                     .OrderBy(l => l.PDayDate).ThenBy(l => l.Id)
                     .GroupBy(l => l.WeekNumber))
        {
            var n = 0;
            foreach (var letter in week)
            {
                n++;
                _letters.Add((letter, n == 1
                    ? letter.WeekNumber.ToString(CultureInfo.InvariantCulture)
                    : $"{letter.WeekNumber.ToString(CultureInfo.InvariantCulture)}-{n.ToString(CultureInfo.InvariantCulture)}"));
            }
        }

        _letters.Sort((a, b) => a.Letter.PDayDate != b.Letter.PDayDate
            ? a.Letter.PDayDate.CompareTo(b.Letter.PDayDate)
            : a.Letter.Id.CompareTo(b.Letter.Id));
        _letterKeys = _letters.ToDictionary(x => x.Letter.Id, x => x.Key);
        _hallmarks = input.Hallmarks.Where(h => _filter.Allows(h.Visibility)).ToList();

        var people = input.People.ToDictionary(p => p.Id);
        _chapters = input.Chapters
            .OrderByDescending(c => c.StartDate).ThenByDescending(c => c.Number)
            .Select(c => new SiteChapter(c.Id, c.Kind, c.Number, c.Name, c.StartDate, c.EndDate,
                c.People
                    .Select(cp => people.TryGetValue(cp.PersonId, out var p) && _filter.NameOf(p) is { } name
                        ? new SitePerson(name, cp.Role)
                        : null)
                    .OfType<SitePerson>()
                    .ToList(),
                c.AreaId,
                c.PlaceName))
            .ToList();
        _areas = (input.Areas ?? []).ToDictionary(a => a.Id);
    }

    public SiteJourney Journey
    {
        get
        {
            var j = _in.Journey;
            return new SiteJourney(j.TemplateKey, j.PersonTitle, j.PersonName, j.JourneyName, j.SiteTitle,
                j.MainCity, j.HomeCity, j.StartDate, j.PlannedEndDate, j.TimeZoneId, _filter.Edition);
        }
    }

    public SiteTimeline Timeline()
    {
        var hallmarks = _hallmarks.Select(ToSite).ToList();
        if (Halfway() is { } halfway)
        {
            hallmarks.Add(halfway);
        }

        // Photos already shown inside a letter or a hallmark don't get a separate photo day.
        var shown = new HashSet<Guid>();
        foreach (var (letter, _) in _letters)
        {
            shown.UnionWith(letter.Media.Select(m => m.MediaItemId));
            shown.UnionWith(MediaReferences.Ids(letter.BodyMarkdown));
        }

        foreach (var h in _hallmarks)
        {
            shown.UnionWith(h.Media.Select(m => m.MediaItemId));
        }

        var photoDays = _visibleMedia.Values
            .Where(m => m.Kind is MediaKind.Photo or MediaKind.Video && m.TakenAtUtc is not null && !shown.Contains(m.Id))
            .GroupBy(m => DateOnly.FromDateTime(LocalTime(m)!.Value))
            .OrderByDescending(g => g.Key)
            .Select(g =>
            {
                var items = g.OrderBy(m => m.TakenAtUtc).ToList();
                return new SitePhotoDay(
                    g.Key,
                    ChapterLookup.Covering(_in.Chapters, g.Key)?.Id,
                    items.Select(m => m.Caption).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c)),
                    items.Count(m => m.Kind == MediaKind.Photo),
                    items.Count(m => m.Kind == MediaKind.Video),
                    items.Take(PhotoDayPreview).Select(ToSite).ToList());
            })
            .ToList();

        return new SiteTimeline(
            Journey,
            _chapters,
            _letters.AsEnumerable().Reverse().Select(x => Summary(x.Letter, x.Key)).ToList(),
            hallmarks.OrderByDescending(h => h.Date).ToList(),
            photoDays);
    }

    /// <summary>The letter page for a key from the timeline ("41" or "41-2"), or null if not visible.</summary>
    public SiteLetter? Letter(string key)
    {
        var index = _letters.FindIndex(x => string.Equals(x.Key, key, StringComparison.Ordinal));
        if (index < 0)
        {
            return null;
        }

        var (letter, _) = _letters[index];
        var inline = MediaReferences.Ids(letter.BodyMarkdown).Where(_visibleMedia.ContainsKey).ToList();
        var ordered = inline
            .Concat(letter.Media.OrderBy(m => m.SortOrder).Select(m => m.MediaItemId))
            .Where(_visibleMedia.ContainsKey)
            .Distinct()
            .Select(id => ToSite(_visibleMedia[id]))
            .ToList();
        var body = MediaReferences.KeepOnly(letter.BodyMarkdown, _visibleMedia.Keys.ToHashSet());

        var previous = index > 0 ? Link(_letters[index - 1]) : null;
        var next = index < _letters.Count - 1 ? Link(_letters[index + 1]) : null;
        DateOnly? expected = null;
        if (next is null)
        {
            var candidate = letter.PDayDate.AddDays(7);
            if (candidate >= _today && (_in.Journey.PlannedEndDate is not { } end || candidate <= end))
            {
                expected = candidate;
            }
        }

        var chapterId = letter.ChapterId ?? ChapterLookup.Covering(_in.Chapters, letter.PDayDate)?.Id;
        var chapter = _chapters.FirstOrDefault(c => c.Id == chapterId);
        var area = chapter?.AreaId is { } aid && _areas.TryGetValue(aid, out var a) ? new SiteAreaRef(a.Id, a.Name) : null;
        return new SiteLetter(
            Journey,
            Summary(letter, _letters[index].Key),
            body,
            ordered,
            inline,
            _hallmarks.Where(h => h.LetterId == letter.Id).OrderBy(h => h.Date).Select(ToSite).ToList(),
            chapter,
            previous,
            next,
            expected,
            area);
    }

    private SiteLetterSummary Summary(Letter letter, string key)
    {
        var attached = letter.Media.OrderBy(m => m.SortOrder)
            .Select(m => _visibleMedia.GetValueOrDefault(m.MediaItemId))
            .OfType<MediaItem>()
            .ToList();
        var cover = letter.Media.Where(m => m.Role == LetterMediaRole.Cover)
            .Select(m => _visibleMedia.GetValueOrDefault(m.MediaItemId))
            .FirstOrDefault(m => m?.Kind == MediaKind.Photo)
            ?? attached.FirstOrDefault(m => m.Kind == MediaKind.Photo);
        return new SiteLetterSummary(
            key,
            letter.WeekNumber,
            letter.PDayDate,
            letter.Title,
            MediaReferences.Excerpt(letter.BodyMarkdown),
            letter.ChapterId ?? ChapterLookup.Covering(_in.Chapters, letter.PDayDate)?.Id,
            attached.Count(m => m.Kind == MediaKind.Photo),
            attached.Count(m => m.Kind == MediaKind.Video),
            attached.Count(m => m.Kind == MediaKind.Audio),
            MediaReferences.ReadMinutes(letter.BodyMarkdown),
            letter.Visibility,
            cover is null ? null : ToSite(cover));
    }

    private SiteHallmark ToSite(Hallmark h)
    {
        var type = _in.Template?.HallmarkTypes.FirstOrDefault(t => string.Equals(t.Key, h.Type, StringComparison.OrdinalIgnoreCase));
        var media = h.Media.OrderBy(m => m.SortOrder)
            .Select(m => _visibleMedia.GetValueOrDefault(m.MediaItemId))
            .OfType<MediaItem>()
            .ToList();
        return new SiteHallmark(
            h.Id, h.Type, HallmarkRules.Label(type, h.CustomLabel), h.Date, h.Title, h.Description, h.Starred,
            h.Visibility,
            h.ChapterId ?? ChapterLookup.Covering(_in.Chapters, h.Date)?.Id,
            h.LetterId is { } lid ? _letterKeys.GetValueOrDefault(lid) : null,
            media.Count(m => m.Kind == MediaKind.Photo),
            media.Count(m => m.Kind == MediaKind.Video),
            media.Select(ToSite).ToList(),
            Computed: false);
    }

    /// <summary>The template's computed halfway point, once it has passed.</summary>
    private SiteHallmark? Halfway()
    {
        var type = _in.Template?.HallmarkTypes.FirstOrDefault(t => t.Computed && t.Key == HalfwayType);
        if (type is null || _in.Journey.PlannedEndDate is not { } end || end <= _in.Journey.StartDate)
        {
            return null;
        }

        var start = _in.Journey.StartDate;
        var date = start.AddDays((end.DayNumber - start.DayNumber) / 2);
        if (date > _today)
        {
            return null;
        }

        return new SiteHallmark(Guid.Empty, type.Key, type.Label, date, type.Label, null, type.StarredByDefault,
            Visibility.Public, ChapterLookup.Covering(_in.Chapters, date)?.Id, null, 0, 0, [], Computed: true);
    }

    private static SiteLetterLink Link((Letter Letter, string Key) x) =>
        new(x.Key, x.Letter.WeekNumber, x.Letter.PDayDate, x.Letter.Title);

    private SiteMedia ToSite(MediaItem m) =>
        new(m.Id, m.Kind, m.Width, m.Height, m.Caption, LocalTime(m), m.DurationMs);

    /// <summary>Capture time in the journey's time zone, like everywhere else in the app (PRODUCT_SPEC.md §4).</summary>
    private DateTime? LocalTime(MediaItem m) =>
        m.TakenAtUtc is { } utc ? DateTime.SpecifyKind(_calendar.ToLocal(utc), DateTimeKind.Unspecified) : null;
}
