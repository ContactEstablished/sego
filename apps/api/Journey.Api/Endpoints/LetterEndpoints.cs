using System.Globalization;
using Journey.Api.Library;
using Journey.Core.Domain;
using Journey.Data;
using Microsoft.EntityFrameworkCore;
using static Journey.Api.Endpoints.UserErrors;

namespace Journey.Api.Endpoints;

/// <summary>Weekly letters: list, write/paste, edit, attach media. Emails arrive through the import jobs.</summary>
public static class LetterEndpoints
{
    public sealed record LetterSummaryDto(
        Guid Id, int WeekNumber, DateOnly PDayDate, string Title, string Excerpt, Guid? ChapterId,
        Guid? EffectiveChapterId, Visibility Visibility, int MediaCount, bool FromEmail);

    public sealed record LetterMediaDto(Guid MediaId, LetterMediaRole Role, MediaEndpoints.MediaDto Media);

    public sealed record LinkedHallmarkDto(Guid Id, string Type, string Title, DateOnly Date);

    public sealed record LetterDto(
        Guid Id, int WeekNumber, DateOnly PDayDate, string Title, string BodyMarkdown, Guid? ChapterId,
        Guid? EffectiveChapterId, Visibility Visibility, string? SourceRelativePath,
        IReadOnlyList<LetterMediaDto> Media, IReadOnlyList<LinkedHallmarkDto> Hallmarks);

    /// <summary>
    /// <see cref="WeekNumber"/> null → worked out from the date. <see cref="ChapterId"/> null →
    /// automatic (the chapter covering the date, which follows later changes to chapter dates).
    /// <see cref="Media"/> null → leave the attachments as they are; otherwise the full list, in order.
    /// </summary>
    public sealed record LetterInput(
        string? Title, DateOnly PDayDate, int? WeekNumber, Guid? ChapterId, string? BodyMarkdown,
        Visibility? Visibility, IReadOnlyList<Guid>? Media);

    public sealed record WeekInfo(DateOnly Date, int WeekNumber, Guid? ChapterId, string? ChapterName);

    public sealed record AddMediaRequest(IReadOnlyList<Guid>? Ids);

    public const int MaxTitleLength = 300;
    public const int MaxBodyLength = 200_000;

    public static IEndpointRouteBuilder MapLetterEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/letters");

        group.MapGet("/", async (LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            await using var db = session.CreateDbContext();
            var chapters = await db.Chapters.AsNoTracking().ToListAsync(ct);
            var letters = await db.Letters.AsNoTracking().Include(l => l.Media)
                .OrderByDescending(l => l.PDayDate).ThenByDescending(l => l.Id).ToListAsync(ct);
            return Results.Ok(letters.Select(l => new LetterSummaryDto(
                l.Id, l.WeekNumber, l.PDayDate, l.Title, MediaReferences.Excerpt(l.BodyMarkdown, 140), l.ChapterId,
                l.ChapterId ?? ChapterLookup.Covering(chapters, l.PDayDate)?.Id, l.Visibility, l.Media.Count,
                l.SourceRelativePath is not null)).ToList());
        });

        // What a date means: its week number and chapter (the editor shows these as the date changes).
        group.MapGet("/week", async (DateOnly? date, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            await using var db = session.CreateDbContext();
            var journey = await db.Journeys.AsNoTracking().FirstAsync(ct);
            var calendar = new JourneyCalendar(journey.StartDate, journey.TimeZoneId);
            var day = date ?? DateOnly.FromDateTime(calendar.ToLocal(DateTime.UtcNow));
            var chapter = ChapterLookup.Covering(await db.Chapters.AsNoTracking().ToListAsync(ct), day);
            return Results.Ok(new WeekInfo(day, calendar.WeekNumber(day), chapter?.Id, chapter?.Name));
        });

        group.MapGet("/{id:guid}", async (Guid id, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            await using var db = session.CreateDbContext();
            return await LoadAsync(db, id, ct) is { } dto ? Results.Ok(dto) : Gone();
        });

        group.MapPost("/", async (LetterInput input, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            if (Validate(input) is { } problem) return problem;
            await using var db = session.CreateDbContext();
            var letter = new Letter { Title = "" };
            if (await ApplyAsync(db, letter, input, ct) is { } bad) return bad;
            db.Letters.Add(letter);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await LoadAsync(db, letter.Id, ct));
        });

        group.MapPut("/{id:guid}", async (Guid id, LetterInput input, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            if (Validate(input) is { } problem) return problem;
            await using var db = session.CreateDbContext();
            var letter = await db.Letters.Include(l => l.Media).FirstOrDefaultAsync(l => l.Id == id, ct);
            if (letter is null) return Gone();
            if (await ApplyAsync(db, letter, input, ct) is { } bad) return bad;
            await db.SaveChangesAsync(ct);
            return Results.Ok(await LoadAsync(db, id, ct));
        });

        // "Add to letter" from the Inbox: appends to the gallery, skipping ones already attached.
        group.MapPost("/{id:guid}/media", async (Guid id, AddMediaRequest request, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            var ids = request.Ids?.Distinct().ToList() ?? [];
            if (ids.Count == 0) return Problem("Nothing was selected.", "Select one or more items first.");
            await using var db = session.CreateDbContext();
            var letter = await db.Letters.Include(l => l.Media).FirstOrDefaultAsync(l => l.Id == id, ct);
            if (letter is null) return Gone();
            if (await MissingMediaAsync(db, ids, ct)) return MediaGone();
            var order = letter.Media.Count == 0 ? 0 : letter.Media.Max(m => m.SortOrder) + 1;
            foreach (var mediaId in ids.Where(m => letter.Media.All(x => x.MediaItemId != m)))
            {
                letter.Media.Add(new LetterMedia { LetterId = id, MediaItemId = mediaId, SortOrder = order++, Role = LetterMediaRole.Gallery });
            }

            await db.SaveChangesAsync(ct);
            return Results.Ok(await LoadAsync(db, id, ct));
        });

        group.MapDelete("/{id:guid}", async (Guid id, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            await using var db = session.CreateDbContext();
            // Photos stay in the library and hallmarks just lose the link; the saved .eml stays in letters/.
            var deleted = await db.Letters.Where(l => l.Id == id).ExecuteDeleteAsync(ct);
            return deleted == 0 ? Gone() : Results.NoContent();
        });

        return app;
    }

    private static IResult? Validate(LetterInput input)
    {
        if (input.PDayDate == default) return Problem("The date is missing.", "Pick the day the letter was written.");
        if (input.Title is { Length: > MaxTitleLength }) return Problem("That title is too long.", $"Keep it under {MaxTitleLength} characters.");
        if (input.BodyMarkdown is { Length: > MaxBodyLength }) return Problem("That letter is too long to save in one piece.", "Split it into two letters.");
        if (input.WeekNumber is < -520 or > 1040) return Problem("That week number doesn't look right.", "Clear it to have it worked out from the date.");
        return null;
    }

    private static async Task<IResult?> ApplyAsync(JourneyDbContext db, Letter letter, LetterInput input, CancellationToken ct)
    {
        var journey = await db.Journeys.AsNoTracking().FirstAsync(ct);
        var calendar = new JourneyCalendar(journey.StartDate, journey.TimeZoneId);
        if (input.ChapterId is { } chapterId && !await db.Chapters.AnyAsync(c => c.Id == chapterId, ct))
        {
            return Problem("That chapter is no longer in the list.", "Refresh the page and pick it again.");
        }

        letter.PDayDate = input.PDayDate;
        letter.WeekNumber = input.WeekNumber ?? calendar.WeekNumber(input.PDayDate);
        letter.Title = string.IsNullOrWhiteSpace(input.Title)
            ? $"Week {letter.WeekNumber.ToString(CultureInfo.InvariantCulture)}"
            : input.Title.Trim();
        letter.BodyMarkdown = (input.BodyMarkdown ?? "").ReplaceLineEndings("\n").Trim();
        letter.ChapterId = input.ChapterId;
        letter.Visibility = input.Visibility ?? letter.Visibility;

        if (input.Media is { } wanted)
        {
            var ids = wanted.Distinct().ToList();
            if (await MissingMediaAsync(db, ids, ct)) return MediaGone();
            var inline = MediaReferences.Ids(letter.BodyMarkdown).ToHashSet();
            var existing = letter.Media.ToDictionary(m => m.MediaItemId);
            letter.Media.RemoveAll(m => !ids.Contains(m.MediaItemId));
            for (var i = 0; i < ids.Count; i++)
            {
                if (!existing.TryGetValue(ids[i], out var link))
                {
                    link = new LetterMedia { LetterId = letter.Id, MediaItemId = ids[i] };
                    letter.Media.Add(link);
                }

                link.SortOrder = i;
                link.Role = inline.Contains(ids[i]) ? LetterMediaRole.Inline
                    : link.Role == LetterMediaRole.Cover ? LetterMediaRole.Cover
                    : LetterMediaRole.Gallery;
            }
        }

        return null;
    }

    private static async Task<bool> MissingMediaAsync(JourneyDbContext db, List<Guid> ids, CancellationToken ct) =>
        ids.Count > 0 && await db.MediaItems.CountAsync(m => ids.Contains(m.Id), ct) != ids.Count;

    private static IResult MediaGone() =>
        Problem("One of those photos is no longer in the library.", "Refresh the page and pick them again.");

    internal static async Task<LetterDto?> LoadAsync(JourneyDbContext db, Guid id, CancellationToken ct)
    {
        var letter = await db.Letters.AsNoTracking()
            .Include(l => l.Media).ThenInclude(m => m.MediaItem)
            .FirstOrDefaultAsync(l => l.Id == id, ct);
        if (letter is null)
        {
            return null;
        }

        var calendar = await MediaEndpoints.CalendarAsync(db, ct);
        var chapters = await db.Chapters.AsNoTracking().ToListAsync(ct);
        var hallmarks = await db.Hallmarks.AsNoTracking().Where(h => h.LetterId == id).OrderBy(h => h.Date)
            .Select(h => new LinkedHallmarkDto(h.Id, h.Type, h.Title, h.Date)).ToListAsync(ct);
        return new LetterDto(
            letter.Id, letter.WeekNumber, letter.PDayDate, letter.Title, letter.BodyMarkdown, letter.ChapterId,
            letter.ChapterId ?? ChapterLookup.Covering(chapters, letter.PDayDate)?.Id, letter.Visibility,
            letter.SourceRelativePath,
            letter.Media.OrderBy(m => m.SortOrder)
                .Where(m => m.MediaItem is not null)
                .Select(m => new LetterMediaDto(m.MediaItemId, m.Role, MediaEndpoints.ToDto(m.MediaItem!, calendar)))
                .ToList(),
            hallmarks);
    }
}
