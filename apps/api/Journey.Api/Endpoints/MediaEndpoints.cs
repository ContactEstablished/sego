using System.Globalization;
using Journey.Api.Library;
using Journey.Core.Domain;
using Journey.Core.Library;
using Journey.Ingest.Images;
using Microsoft.EntityFrameworkCore;

namespace Journey.Api.Endpoints;

public static class MediaEndpoints
{
    /// <summary>A media item for the studio. Times are shown in the journey's time zone.</summary>
    public sealed record MediaDto(
        Guid Id,
        MediaKind Kind,
        string MimeType,
        string OriginalFileName,
        int? Width,
        int? Height,
        DateTime? TakenAtUtc,
        string? TakenAtLocal,
        int? Week,
        double? Lat,
        double? Lon,
        LocationSource LocationSource,
        MediaSource Source,
        string? Caption,
        bool Starred,
        Visibility Visibility,
        bool Hidden,
        bool HasPreview);

    /// <summary>Bulk update: every field left out is unchanged.</summary>
    public sealed record MediaUpdate(IReadOnlyList<Guid>? Ids, bool? Starred, Visibility? Visibility, bool? Hidden, string? Caption);

    public const int MaxCaptionLength = 2000;

    public static IEndpointRouteBuilder MapMediaEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/media");

        group.MapGet("/", async (LibrarySession session, bool? includeHidden, CancellationToken ct) =>
        {
            if (!session.IsOpen)
            {
                return NoLibrary();
            }

            await using var db = session.CreateDbContext();
            var calendar = await CalendarAsync(db, ct);
            var query = db.MediaItems.AsNoTracking();
            if (includeHidden != true)
            {
                query = query.Where(m => !m.Hidden);
            }

            var items = await query.OrderByDescending(m => m.TakenAtUtc).ThenByDescending(m => m.Id).ToListAsync(ct);
            return Results.Ok(items.Select(m => ToDto(m, calendar)).ToList());
        });

        group.MapPatch("/", async (MediaUpdate update, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen)
            {
                return NoLibrary();
            }

            var ids = update.Ids?.Distinct().ToList() ?? [];
            if (ids.Count == 0)
            {
                return UserErrors.Problem("Nothing was selected.", "Select one or more items first.");
            }

            if (update.Caption is { Length: > MaxCaptionLength })
            {
                return UserErrors.Problem("That caption is too long.", $"Keep captions under {MaxCaptionLength} characters.");
            }

            await using var db = session.CreateDbContext();
            var items = await db.MediaItems.Where(m => ids.Contains(m.Id)).ToListAsync(ct);
            if (items.Count == 0)
            {
                return UserErrors.Problem("Those items are no longer in the library.", "Refresh the page.", StatusCodes.Status404NotFound);
            }

            foreach (var item in items)
            {
                if (update.Starred is { } starred) item.Starred = starred;
                if (update.Visibility is { } visibility) item.Visibility = visibility;
                if (update.Hidden is { } hidden) item.Hidden = hidden;
                if (update.Caption is not null) item.Caption = string.IsNullOrWhiteSpace(update.Caption) ? null : update.Caption.Trim();
            }

            await db.SaveChangesAsync(ct);
            var calendar = await CalendarAsync(db, ct);
            return Results.Ok(items.Select(m => ToDto(m, calendar)).ToList());
        });

        group.MapGet("/{id:guid}/thumb", (Guid id, LibrarySession session, CancellationToken ct) => DerivedAsync(id, DerivedSize.Thumb, session, ct));
        group.MapGet("/{id:guid}/web", (Guid id, LibrarySession session, CancellationToken ct) => DerivedAsync(id, DerivedSize.Web, session, ct));

        group.MapGet("/{id:guid}/original", async (Guid id, LibrarySession session, CancellationToken ct) =>
        {
            var root = session.Root;
            if (root is null)
            {
                return NoLibrary();
            }

            await using var db = session.CreateDbContext();
            var item = await db.MediaItems.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);
            if (item is null)
            {
                return Results.NotFound();
            }

            var path = LibraryLayout.ToAbsolute(root, item.RelativePath);
            return File.Exists(path)
                ? Results.File(path, item.MimeType, item.OriginalFileName, enableRangeProcessing: true)
                : UserErrors.Problem("The original file is missing from the library folder.", "If you moved or renamed files inside the library folder, put them back.", StatusCodes.Status404NotFound);
        });

        return app;
    }

    /// <summary>Serves a derived image, making it on the spot if the background job hasn't yet.</summary>
    private static async Task<IResult> DerivedAsync(Guid id, DerivedSize size, LibrarySession session, CancellationToken ct)
    {
        var root = session.Root;
        if (root is null)
        {
            return NoLibrary();
        }

        var path = DerivedImages.AbsolutePath(root, id, size);
        if (!File.Exists(path))
        {
            await using var db = session.CreateDbContext();
            var item = await db.MediaItems.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);
            if (item is null || !DerivedImages.CanDerive(item))
            {
                return Results.NotFound();
            }

            try
            {
                await Task.Run(() => DerivedImages.Ensure(root, item), ct);
            }
            catch (Exception ex) when (ex is ImageMagick.MagickException or IOException)
            {
                return Results.NotFound();
            }
        }

        // Derived files are named by media id and never change, so the browser may cache them.
        return new CachedResult(Results.File(path, "image/jpeg", lastModified: File.GetLastWriteTimeUtc(path)));
    }

    internal static async Task<JourneyCalendar> CalendarAsync(Journey.Data.JourneyDbContext db, CancellationToken ct)
    {
        var journey = await db.Journeys.AsNoTracking().FirstAsync(ct);
        return new JourneyCalendar(journey.StartDate, journey.TimeZoneId);
    }

    internal static MediaDto ToDto(MediaItem m, JourneyCalendar calendar)
    {
        DateTime? local = m.TakenAtUtc is { } utc ? calendar.ToLocal(utc) : null;
        return new MediaDto(
            m.Id, m.Kind, m.MimeType, m.OriginalFileName, m.Width, m.Height, m.TakenAtUtc,
            local?.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture),
            local is { } l ? calendar.WeekNumber(DateOnly.FromDateTime(l)) : null,
            m.Lat, m.Lon, m.LocationSource, m.Source, m.Caption, m.Starred, m.Visibility, m.Hidden,
            DerivedImages.CanDerive(m));
    }

    private static IResult NoLibrary() =>
        UserErrors.Problem("No journey library is open.", "Finish Setup, or open your library folder from Settings.", StatusCodes.Status409Conflict);

    private sealed class CachedResult(IResult inner) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            return inner.ExecuteAsync(httpContext);
        }
    }
}
