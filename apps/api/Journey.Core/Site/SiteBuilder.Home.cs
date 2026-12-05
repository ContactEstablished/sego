using Journey.Core.Domain;

namespace Journey.Core.Site;

public sealed partial class SiteBuilder
{
    private const int HomeHallmarks = 12;
    private const int HomePhotos = 12;
    private const int GreetingMaxChars = 40;

    /// <summary>The "This week" page: latest letter, where they are now, progress, hallmarks and recent photos.</summary>
    public SiteHome Home()
    {
        var latest = _letters.Count > 0 ? _letters[^1] : default;
        var homeLetter = latest.Letter is null ? null : HomeLetter(latest.Letter, latest.Key);

        var hallmarks = _hallmarks.Select(ToSite).ToList();
        if (Halfway() is { } halfway)
        {
            hallmarks.Add(halfway);
        }

        hallmarks = hallmarks.OrderBy(h => h.Date).ThenBy(h => h.Title, StringComparer.Ordinal).ToList();
        var (photos, from, to) = ThisWeeksPhotos(latest.Letter?.PDayDate);

        return new SiteHome(
            Journey,
            _today,
            homeLetter,
            homeLetter?.Summary.Cover ?? (photos.Count > 0 ? photos[0] : null),
            Now(),
            Progress(hallmarks),
            Stats(hallmarks),
            hallmarks.Skip(Math.Max(0, hallmarks.Count - HomeHallmarks)).ToList(),
            photos,
            from,
            to);
    }

    private SiteHomeLetter HomeLetter(Letter letter, string key)
    {
        var summary = Summary(letter, key);
        var body = MediaReferences.KeepOnly(letter.BodyMarkdown, _visibleMedia.Keys.ToHashSet());
        var paragraphs = body.ReplaceLineEndings("\n")
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => MediaReferences.PlainText(p).Length > 0)
            .ToList();

        // A short first line like "Hola familia!" or "Dear family," is shown as the greeting.
        string? greeting = null;
        if (paragraphs.Count > 1 && MediaReferences.PlainText(paragraphs[0]) is { Length: <= GreetingMaxChars } first
            && first.TrimEnd() is [.., '!' or ',' or ':'])
        {
            greeting = first.Trim();
            paragraphs.RemoveAt(0);
        }

        var chapter = _chapters.FirstOrDefault(c => c.Id == summary.ChapterId);
        var area = chapter?.AreaId is { } aid && _areas.TryGetValue(aid, out var a) ? new SiteAreaRef(a.Id, a.Name) : null;
        return new SiteHomeLetter(summary, greeting, MediaReferences.Excerpt(string.Join("\n\n", paragraphs), 220), area, chapter?.Name);
    }

    private SiteNow? Now()
    {
        if (_today < _in.Journey.StartDate || ChapterLookup.Covering(_in.Chapters, _today) is not { } current)
        {
            return null;
        }

        var chapter = _chapters.First(c => c.Id == current.Id);
        var area = chapter.AreaId is { } aid && _areas.TryGetValue(aid, out var a) ? new SiteAreaRef(a.Id, a.Name) : null;
        return new SiteNow(
            chapter,
            area,
            _calendar.WeekNumber(_today),
            NextEntryDay(),
            _in.Chapters.Count(c => c.Kind == ChapterKind.Transfer));
    }

    /// <summary>The next P-day (the template's letter weekday), today included, while the journey lasts.</summary>
    private DateOnly? NextEntryDay()
    {
        if (_in.Template is null || !Enum.TryParse<DayOfWeek>(_in.Template.Defaults.EntryWeekday, ignoreCase: true, out var weekday))
        {
            return null;
        }

        var next = _today.AddDays(((int)weekday - (int)_today.DayOfWeek + 7) % 7);
        return _in.Journey.PlannedEndDate is { } end && next > end ? null : next;
    }

    private SiteProgress Progress(IReadOnlyList<SiteHallmark> hallmarks)
    {
        var j = _in.Journey;
        var past = hallmarks.Where(h => h.Date <= _today).ToList();
        var real = _in.Chapters
            .Where(c => c.Kind is ChapterKind.Training or ChapterKind.Transfer)
            .OrderBy(c => c.StartDate).ThenBy(c => c.Number)
            .ToList();
        var chapters = real
            .Select((c, i) =>
            {
                // An open-ended stay (often the training one) is over once the next chapter has started.
                var laterStarted = real.Skip(i + 1).Any(n => n.StartDate <= _today);
                var state = c.StartDate > _today ? ProgressState.Future
                    : (c.EndDate is { } end && end < _today) || (c.EndDate is null && laterStarted) ? ProgressState.Past
                    : ProgressState.Current;
                var inside = past.Where(h => h.ChapterId == c.Id).ToList();
                return new SiteProgressChapter(c.Id, c.Kind, c.Number, c.Name, c.StartDate, c.EndDate, state,
                    inside.Count(h => h.Starred), inside.Count(h => !h.Starred));
            })
            .ToList();
        chapters.AddRange(PlannedChapters(real));

        DateOnly? halfway = j.PlannedEndDate is { } e && e > j.StartDate
            ? j.StartDate.AddDays((e.DayNumber - j.StartDate.DayNumber) / 2)
            : null;
        return new SiteProgress(
            j.StartDate, j.PlannedEndDate, _today, halfway,
            MonthsBetween(j.StartDate, Min(_today, j.PlannedEndDate)),
            j.PlannedEndDate is { } planned ? MonthsBetween(j.StartDate, planned, roundUp: true) : null,
            chapters,
            past.Select(h => new SiteProgressMark(h.Date, h.ChapterId, h.Title, h.Starred)).ToList());
    }

    /// <summary>
    /// The chapters still to come, at the template's usual length, up to the planned end, so the strip
    /// shows the whole journey (authors add each chapter as it happens).
    /// </summary>
    private List<SiteProgressChapter> PlannedChapters(List<Chapter> real)
    {
        var planned = new List<SiteProgressChapter>();
        if (_in.Journey.PlannedEndDate is not { } end || _in.Template is not { } template || template.Defaults.ChapterLengthWeeks < 1)
        {
            return planned;
        }

        var days = template.Defaults.ChapterLengthWeeks * 7;
        var last = real.Count > 0 ? real[^1] : null;
        var start = last is null ? _in.Journey.StartDate
            : last.EndDate is { } lastEnd ? lastEnd.AddDays(1)
            : last.StartDate.AddDays(days);
        var number = real.Where(c => c.Kind == ChapterKind.Transfer).Select(c => c.Number ?? 0).DefaultIfEmpty(0).Max();
        var term = template.Terms.GetValueOrDefault("chapter") ?? "chapter";
        var label = term.Length > 0 ? char.ToUpperInvariant(term[0]) + term[1..] : term;
        while (start <= end && planned.Count < 60)
        {
            number++;
            var finish = start.AddDays(days - 1) > end ? end : start.AddDays(days - 1);
            planned.Add(new SiteProgressChapter(Guid.Empty, ChapterKind.Transfer, number, $"{label} {number}", start, finish,
                ProgressState.Future, 0, 0, Planned: true));
            start = finish.AddDays(1);
        }

        return planned;
    }

    private SiteStats Stats(IReadOnlyList<SiteHallmark> hallmarks)
    {
        var started = _in.Chapters.Where(c => c.StartDate <= _today).Select(c => c.Id).ToHashSet();
        var startedSite = _chapters.Where(c => started.Contains(c.Id)).ToList();
        return new SiteStats(
            MonthsBetween(_in.Journey.StartDate, Min(_today, _in.Journey.PlannedEndDate)),
            startedSite.Count(c => c.Kind == ChapterKind.Transfer),
            startedSite.Where(c => c.AreaId is not null).Select(c => c.AreaId).Distinct().Count(),
            startedSite.SelectMany(c => c.People)
                .Where(p => p.Role is ChapterPersonRole.Companion or ChapterPersonRole.Trainer or ChapterPersonRole.Trainee)
                .Select(p => p.Name).Distinct(StringComparer.Ordinal).Count(),
            hallmarks.Count(h => h.Starred && h.Date <= _today),
            _letters.Count,
            _visibleMedia.Values.Count(m => m.Kind == MediaKind.Photo));
    }

    /// <summary>
    /// Photos from the 7 days ending on the latest letter's P-day, or on the newest photo's day if that's
    /// later (but never after today), newest first.
    /// </summary>
    private (IReadOnlyList<SiteMedia> Photos, DateOnly? From, DateOnly? To) ThisWeeksPhotos(DateOnly? latestLetter)
    {
        var dated = _visibleMedia.Values
            .Where(m => m.Kind == MediaKind.Photo && m.TakenAtUtc is not null)
            .Select(m => (Media: m, Day: DateOnly.FromDateTime(LocalTime(m)!.Value)))
            .Where(x => x.Day <= _today)
            .ToList();
        if (dated.Count == 0)
        {
            return ([], null, null);
        }

        var newest = dated.Max(x => x.Day);
        var to = latestLetter is { } l && l > newest ? Min(l, _today) ?? l : newest;
        var from = to.AddDays(-6);
        var photos = dated.Where(x => x.Day >= from && x.Day <= to)
            .OrderByDescending(x => x.Media.TakenAtUtc)
            .Take(HomePhotos)
            .Select(x => ToSite(x.Media))
            .ToList();
        return (photos, from, to);
    }

    private static DateOnly? Min(DateOnly a, DateOnly? b) => b is { } bb && bb < a ? bb : a;

    /// <summary>Whole months from <paramref name="from"/> to <paramref name="to"/> (0 before the start).</summary>
    public static int MonthsBetween(DateOnly from, DateOnly? to, bool roundUp = false)
    {
        if (to is not { } end || end <= from)
        {
            return 0;
        }

        var months = (end.Year - from.Year) * 12 + end.Month - from.Month;
        if (end.Day < from.Day)
        {
            months--;
        }

        if (roundUp && from.AddMonths(months) < end)
        {
            months++;
        }

        return months;
    }
}
