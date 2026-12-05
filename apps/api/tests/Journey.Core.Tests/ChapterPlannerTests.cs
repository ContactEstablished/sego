using Journey.Core.Domain;

namespace Journey.Core.Tests;

public class ChapterPlannerTests
{
    private static readonly DateOnly Start = new(2026, 1, 5);

    [Fact]
    public void First_numbered_chapter_starts_on_the_journey_start()
    {
        // Pre-chapters (call, training) don't count towards the numbering.
        var existing = new[]
        {
            new Chapter { Kind = ChapterKind.Call, Name = "Call", StartDate = Start },
            new Chapter { Kind = ChapterKind.Training, Name = "Training", StartDate = Start },
        };

        var s = ChapterPlanner.SuggestNext(existing, Start, 6);

        Assert.Equal(1, s.Number);
        Assert.Equal(Start, s.StartDate);
        Assert.Equal(new DateOnly(2026, 2, 15), s.EndDate); // 6 weeks, inclusive
    }

    [Fact]
    public void Next_chapter_follows_the_latest_end_date()
    {
        var existing = new[]
        {
            new Chapter { Kind = ChapterKind.Transfer, Number = 1, Name = "1", StartDate = Start, EndDate = new DateOnly(2026, 2, 20) },
        };

        var s = ChapterPlanner.SuggestNext(existing, Start, 6);

        Assert.Equal(2, s.Number);
        Assert.Equal(new DateOnly(2026, 2, 21), s.StartDate);
    }

    [Fact]
    public void Without_an_end_date_the_next_one_starts_a_chapter_length_later()
    {
        var existing = new[] { new Chapter { Kind = ChapterKind.Transfer, Number = 3, Name = "3", StartDate = Start } };
        var s = ChapterPlanner.SuggestNext(existing, Start, 4);
        Assert.Equal(4, s.Number);
        Assert.Equal(Start.AddDays(28), s.StartDate);
    }

    [Theory]
    [InlineData("", "2026-01-05", null, "The name is missing.")]
    [InlineData("T1", "2026-01-05", "2026-01-04", "The end date is before the start date.")]
    [InlineData("T1", "2026-01-05", "2026-01-05", null)]
    public void Validation_explains_the_problem(string name, string start, string? end, string? expected)
    {
        var problem = ChapterPlanner.Validate(name, DateOnly.Parse(start, System.Globalization.CultureInfo.InvariantCulture),
            end is null ? null : DateOnly.Parse(end, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(expected, problem?.WhatHappened);
    }
}
