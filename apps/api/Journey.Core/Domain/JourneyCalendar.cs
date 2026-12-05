namespace Journey.Core.Domain;

/// <summary>Converts between UTC and the journey's local time, and numbers weeks from the start date.</summary>
public sealed class JourneyCalendar
{
    public JourneyCalendar(DateOnly startDate, string timeZoneId)
    {
        StartDate = startDate;
        Zone = FindZone(timeZoneId);
    }

    public DateOnly StartDate { get; }

    public TimeZoneInfo Zone { get; }

    public static TimeZoneInfo FindZone(string timeZoneId) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var zone) ? zone : TimeZoneInfo.Utc;

    public DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    /// <summary>
    /// A wall-clock time with no recorded offset (common on phones) is taken to be journey-local.
    /// Returns UTC and the offset in minutes that applied at that moment.
    /// </summary>
    public (DateTime Utc, int OffsetMinutes) FromLocal(DateTime local)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        // In a DST gap the wall-clock time doesn't exist; nudge forward an hour like clocks do.
        if (Zone.IsInvalidTime(unspecified))
        {
            unspecified = unspecified.AddHours(1);
        }

        var offset = Zone.GetUtcOffset(unspecified);
        return (DateTime.SpecifyKind(unspecified - offset, DateTimeKind.Utc), (int)offset.TotalMinutes);
    }

    public int OffsetMinutesAt(DateTime utc) => (int)Zone.GetUtcOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).TotalMinutes;

    /// <summary>Week 1 starts on the start date. Dates before the start get 0 or negative numbers.</summary>
    public int WeekNumber(DateOnly localDate)
    {
        var days = localDate.DayNumber - StartDate.DayNumber;
        return (int)Math.Floor(days / 7.0) + 1;
    }
}
