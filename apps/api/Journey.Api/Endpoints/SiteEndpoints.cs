using Journey.Api.Library;
using Journey.Core.Domain;
using Journey.Core.Site;
using Journey.Core.Templates;
using Journey.Data;
using Microsoft.EntityFrameworkCore;
using static Journey.Api.Endpoints.UserErrors;

namespace Journey.Api.Endpoints;

/// <summary>
/// The follower site's data for the in-app preview. Everything goes through SiteBuilder and its
/// EditionFilter, the same code the exporter uses, so the preview shows exactly what followers get.
/// </summary>
public static class SiteEndpoints
{
    public static IEndpointRouteBuilder MapSiteEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/site");

        group.MapGet("/home", async (string? edition, LibrarySession session, TemplateCatalog templates, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            if (ParseEdition(edition) is not { } e) return BadEdition();
            await using var db = session.CreateDbContext();
            return Results.Ok((await BuilderAsync(db, templates, e, ct)).Home());
        });

        group.MapGet("/timeline", async (string? edition, LibrarySession session, TemplateCatalog templates, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            if (ParseEdition(edition) is not { } e) return BadEdition();
            await using var db = session.CreateDbContext();
            return Results.Ok((await BuilderAsync(db, templates, e, ct)).Timeline());
        });

        group.MapGet("/letters/{key}", async (string key, string? edition, LibrarySession session, TemplateCatalog templates, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            if (ParseEdition(edition) is not { } e) return BadEdition();
            await using var db = session.CreateDbContext();
            return (await BuilderAsync(db, templates, e, ct)).Letter(key) is { } letter
                ? Results.Ok(letter)
                : Problem("That letter isn't in this edition.", "Go back to the timeline.", StatusCodes.Status404NotFound);
        });

        group.MapGet("/map", async (string? edition, LibrarySession session, TemplateCatalog templates, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            if (ParseEdition(edition) is not { } e) return BadEdition();
            await using var db = session.CreateDbContext();
            return Results.Ok((await BuilderAsync(db, templates, e, ct)).Map());
        });

        return app;
    }

    internal static async Task<SiteBuilder> BuilderAsync(JourneyDbContext db, TemplateCatalog templates, Edition edition, CancellationToken ct)
    {
        var (input, today) = await LoadInputAsync(db, templates, ct);
        return new SiteBuilder(input, edition, today);
    }

    /// <summary>Everything the site builder reads, and today's date in the journey's time zone.</summary>
    internal static async Task<(SiteInput Input, DateOnly Today)> LoadInputAsync(JourneyDbContext db, TemplateCatalog templates, CancellationToken ct)
    {
        var journey = await db.Journeys.AsNoTracking().FirstAsync(ct);
        var input = new SiteInput(
            journey,
            templates.Find(journey.TemplateKey),
            await db.Chapters.AsNoTracking().Include(c => c.People).ToListAsync(ct),
            await db.People.AsNoTracking().ToListAsync(ct),
            await db.Letters.AsNoTracking().Include(l => l.Media).ToListAsync(ct),
            await db.Hallmarks.AsNoTracking().Include(h => h.Media).ToListAsync(ct),
            await db.MediaItems.AsNoTracking().ToListAsync(ct),
            await db.Areas.AsNoTracking().ToListAsync(ct),
            await db.MapFiles.AsNoTracking().ToListAsync(ct));
        var calendar = new JourneyCalendar(journey.StartDate, journey.TimeZoneId);
        return (input, DateOnly.FromDateTime(calendar.ToLocal(DateTime.UtcNow)));
    }

    private static Edition? ParseEdition(string? value) =>
        string.IsNullOrEmpty(value) ? Edition.Family : Enum.TryParse<Edition>(value, ignoreCase: true, out var e) ? e : null;

    private static IResult BadEdition() =>
        Problem("That edition isn't one the site knows.", "Choose Family or Public.");
}
