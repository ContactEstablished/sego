using Journey.Api.Library;
using Journey.Core.Domain;
using Journey.Core.Templates;
using Journey.Data;
using Microsoft.EntityFrameworkCore;
using static Journey.Api.Endpoints.UserErrors;

namespace Journey.Api.Endpoints;

/// <summary>Hallmarks: typed, dated moments (types come from the journey template).</summary>
public static class HallmarkEndpoints
{
    public sealed record HallmarkDto(
        Guid Id, string Type, string Label, string? CustomLabel, DateOnly Date, string Title, string? Description,
        bool Starred, Visibility Visibility, Guid? ChapterId, Guid? EffectiveChapterId, Guid? LetterId,
        IReadOnlyList<MediaEndpoints.MediaDto> Media);

    /// <summary>Saved hallmark, plus how many linked photos were made more private by its type's rule.</summary>
    public sealed record HallmarkSaved(HallmarkDto Hallmark, int MediaMadePrivate, Visibility? MadePrivateAs);

    /// <summary>
    /// <see cref="Starred"/> / <see cref="Visibility"/> null → the template's defaults for the type.
    /// <see cref="Title"/> empty → the type's label. <see cref="ChapterId"/> null → automatic by date.
    /// <see cref="Media"/> null → unchanged (on edit); otherwise the full list, in order.
    /// </summary>
    public sealed record HallmarkInput(
        string Type, string? CustomLabel, DateOnly Date, string? Title, string? Description, bool? Starred,
        Visibility? Visibility, Guid? ChapterId, Guid? LetterId, IReadOnlyList<Guid>? Media);

    public static IEndpointRouteBuilder MapHallmarkEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/hallmarks");

        group.MapGet("/", async (LibrarySession session, TemplateCatalog templates, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            await using var db = session.CreateDbContext();
            var ids = await db.Hallmarks.AsNoTracking().OrderByDescending(h => h.Date).ThenByDescending(h => h.Id).Select(h => h.Id).ToListAsync(ct);
            return Results.Ok(await LoadAsync(db, templates, ids, ct));
        });

        group.MapPost("/", async (HallmarkInput input, LibrarySession session, TemplateCatalog templates, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            await using var db = session.CreateDbContext();
            var hallmark = new Hallmark { Type = "", Title = "" };
            var result = await ApplyAsync(db, templates, hallmark, input, isNew: true, ct);
            if (result.Problem is { } problem) return problem;
            db.Hallmarks.Add(hallmark);
            await db.SaveChangesAsync(ct);
            var dto = (await LoadAsync(db, templates, [hallmark.Id], ct)).Single();
            return Results.Ok(new HallmarkSaved(dto, result.Lowered, result.Lowered > 0 ? result.Floor : null));
        });

        group.MapPut("/{id:guid}", async (Guid id, HallmarkInput input, LibrarySession session, TemplateCatalog templates, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            await using var db = session.CreateDbContext();
            var hallmark = await db.Hallmarks.Include(h => h.Media).FirstOrDefaultAsync(h => h.Id == id, ct);
            if (hallmark is null) return Gone();
            var result = await ApplyAsync(db, templates, hallmark, input, isNew: false, ct);
            if (result.Problem is { } problem) return problem;
            await db.SaveChangesAsync(ct);
            var dto = (await LoadAsync(db, templates, [id], ct)).Single();
            return Results.Ok(new HallmarkSaved(dto, result.Lowered, result.Lowered > 0 ? result.Floor : null));
        });

        group.MapDelete("/{id:guid}", async (Guid id, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            await using var db = session.CreateDbContext();
            // The photos stay in the library (and keep their visibility).
            var deleted = await db.Hallmarks.Where(h => h.Id == id).ExecuteDeleteAsync(ct);
            return deleted == 0 ? Gone() : Results.NoContent();
        });

        return app;
    }

    private sealed record ApplyResult(IResult? Problem, int Lowered = 0, Visibility? Floor = null);

    private static async Task<ApplyResult> ApplyAsync(
        JourneyDbContext db, TemplateCatalog templates, Hallmark hallmark, HallmarkInput input, bool isNew, CancellationToken ct)
    {
        var journey = await db.Journeys.AsNoTracking().FirstAsync(ct);
        var template = templates.Find(journey.TemplateKey);
        var type = template?.HallmarkTypes.FirstOrDefault(t => string.Equals(t.Key, input.Type, StringComparison.OrdinalIgnoreCase));
        if (type is null || type.Computed)
        {
            return new(Problem("That kind of moment isn't in the list.", "Pick one of the kinds offered."));
        }

        var isCustom = string.Equals(type.Key, HallmarkRules.CustomType, StringComparison.OrdinalIgnoreCase);
        if (isCustom && string.IsNullOrWhiteSpace(input.CustomLabel) && string.IsNullOrWhiteSpace(input.Title))
        {
            return new(Problem("This moment needs a name.", "Type a short name, like \"First snow\"."));
        }

        if (input.Date == default) return new(Problem("The date is missing.", "Pick the day it happened."));
        if (input.Title is { Length: > 300 } || input.CustomLabel is { Length: > 100 }) return new(Problem("That name is too long.", "Keep it shorter."));
        if (input.Description is { Length: > 20_000 }) return new(Problem("That description is too long.", "Keep it under 20,000 characters."));
        if (input.ChapterId is { } cid && !await db.Chapters.AnyAsync(c => c.Id == cid, ct))
        {
            return new(Problem("That chapter is no longer in the list.", "Refresh the page and pick it again."));
        }

        if (input.LetterId is { } lid && !await db.Letters.AnyAsync(l => l.Id == lid, ct))
        {
            return new(Problem("That letter is no longer in the library.", "Refresh the page and pick it again."));
        }

        var typeChanged = !string.Equals(hallmark.Type, type.Key, StringComparison.OrdinalIgnoreCase);
        var (defaultStarred, defaultVisibility) = HallmarkRules.Defaults(type);
        hallmark.Type = type.Key;
        hallmark.CustomLabel = isCustom ? Clean(input.CustomLabel) : null;
        hallmark.Date = input.Date;
        hallmark.Title = Clean(input.Title) ?? HallmarkRules.Label(type, hallmark.CustomLabel);
        hallmark.Description = Clean(input.Description);
        hallmark.Starred = input.Starred ?? (isNew ? defaultStarred : hallmark.Starred);
        hallmark.Visibility = input.Visibility ?? (isNew ? defaultVisibility : hallmark.Visibility);
        hallmark.ChapterId = input.ChapterId;
        hallmark.LetterId = input.LetterId;

        // The privacy rule applies to media as they're linked (and to all of them if the type changes),
        // so an author who later makes a baptism photo Public on purpose isn't overruled by an edit.
        var newlyLinked = new List<Guid>();
        if (input.Media is { } wanted)
        {
            var ids = wanted.Distinct().ToList();
            if (ids.Count > 0 && await db.MediaItems.CountAsync(m => ids.Contains(m.Id), ct) != ids.Count)
            {
                return new(Problem("One of those photos is no longer in the library.", "Refresh the page and pick them again."));
            }

            var existing = hallmark.Media.ToDictionary(m => m.MediaItemId);
            hallmark.Media.RemoveAll(m => !ids.Contains(m.MediaItemId));
            for (var i = 0; i < ids.Count; i++)
            {
                if (!existing.TryGetValue(ids[i], out var link))
                {
                    link = new HallmarkMedia { HallmarkId = hallmark.Id, MediaItemId = ids[i] };
                    hallmark.Media.Add(link);
                    newlyLinked.Add(ids[i]);
                }

                link.SortOrder = i;
            }
        }

        var subject = typeChanged ? hallmark.Media.Select(m => m.MediaItemId).ToList() : newlyLinked;
        var lowered = 0;
        if (subject.Count > 0)
        {
            var media = await db.MediaItems.Where(m => subject.Contains(m.Id)).ToListAsync(ct);
            lowered = HallmarkRules.ApplyMediaPrivacy(type, media);
        }

        return new(null, lowered, HallmarkRules.ParseVisibility(type.DefaultVisibility));
    }

    private static async Task<List<HallmarkDto>> LoadAsync(JourneyDbContext db, TemplateCatalog templates, List<Guid> ids, CancellationToken ct)
    {
        var journey = await db.Journeys.AsNoTracking().FirstAsync(ct);
        var template = templates.Find(journey.TemplateKey);
        var calendar = await MediaEndpoints.CalendarAsync(db, ct);
        var chapters = await db.Chapters.AsNoTracking().ToListAsync(ct);
        var list = await db.Hallmarks.AsNoTracking()
            .Include(h => h.Media).ThenInclude(m => m.MediaItem)
            .Where(h => ids.Contains(h.Id))
            .ToListAsync(ct);
        var byId = list.ToDictionary(h => h.Id);
        return ids.Where(byId.ContainsKey).Select(id =>
        {
            var h = byId[id];
            var type = template?.HallmarkTypes.FirstOrDefault(t => string.Equals(t.Key, h.Type, StringComparison.OrdinalIgnoreCase));
            return new HallmarkDto(
                h.Id, h.Type, HallmarkRules.Label(type, h.CustomLabel), h.CustomLabel, h.Date, h.Title, h.Description,
                h.Starred, h.Visibility, h.ChapterId, h.ChapterId ?? ChapterLookup.Covering(chapters, h.Date)?.Id, h.LetterId,
                h.Media.OrderBy(m => m.SortOrder).Where(m => m.MediaItem is not null)
                    .Select(m => MediaEndpoints.ToDto(m.MediaItem!, calendar)).ToList());
        }).ToList();
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
