namespace Journey.Core.Domain;

/// <summary>Rules for chapters (transfers): numbering, default dates, and validation.</summary>
public static class ChapterPlanner
{
    public sealed record Suggestion(ChapterKind Kind, int Number, DateOnly StartDate, DateOnly EndDate);

    /// <summary>
    /// The next numbered chapter: starts the day after the latest chapter ends (or, if it has no end,
    /// one chapter-length after it starts), and lasts <paramref name="lengthWeeks"/> weeks.
    /// The first one starts on the journey start date.
    /// </summary>
    public static Suggestion SuggestNext(IReadOnlyCollection<Chapter> existing, DateOnly journeyStart, int lengthWeeks)
    {
        var weeks = Math.Clamp(lengthWeeks, 1, 52);
        var numbered = existing.Where(c => c.Kind == ChapterKind.Transfer).ToList();
        var number = numbered.Count == 0 ? 1 : numbered.Max(c => c.Number ?? 0) + 1;

        var last = numbered.OrderByDescending(c => c.StartDate).FirstOrDefault();
        var start = last is null
            ? journeyStart
            : last.EndDate is { } end ? end.AddDays(1) : last.StartDate.AddDays(weeks * 7);

        return new Suggestion(ChapterKind.Transfer, number, start, start.AddDays(weeks * 7 - 1));
    }

    /// <summary>Plain-language problem with the chapter's fields, or null when it's fine.</summary>
    public static (string WhatHappened, string WhatToDo)? Validate(string? name, DateOnly startDate, DateOnly? endDate)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return ("The name is missing.", "Type a name, for example the number or the area.");
        }

        if (name.Trim().Length > 200)
        {
            return ("That name is too long.", "Keep it under 200 characters.");
        }

        if (startDate == default)
        {
            return ("The start date is missing.", "Pick the date it started.");
        }

        if (endDate is { } end && end < startDate)
        {
            return ("The end date is before the start date.", "Check the dates and fix whichever is wrong.");
        }

        return null;
    }
}
