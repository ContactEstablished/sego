using System.Text.RegularExpressions;
using Journey.Api.Library;
using Journey.Core.Domain;
using Journey.Core.Geo;
using Journey.Core.Places;
using Journey.Data;
using Journey.Ingest.Import;
using Microsoft.EntityFrameworkCore;

namespace Journey.Api.Endpoints;

/// <summary>Areas drawn on the city map, the place list, and placing photos by area.</summary>
public static partial class AreaEndpoints
{
    public sealed record AreaDto(Guid Id, string Name, string Color, string PolygonGeoJson, double Lat, double Lon,
        IReadOnlyList<Guid> ChapterIds, int Photos);

    public sealed record AreaInput(string Name, string? Color, string PolygonGeoJson);

    public sealed record PlaceDto(string Label, string Name, string Region, string Country, string CountryCode, double Lat, double Lon, string TimeZone);

    public sealed record PlaceInArea(IReadOnlyList<Guid> Ids, Guid? AreaId);

    public sealed record Coverage(int Exact, int ByArea, int Manual, int NeedsReview);

    /// <summary>Used when an area has no color yet.</summary>
    public const string DefaultColor = "#C2410C";

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColor();

    public static IEndpointRouteBuilder MapAreaEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/places", (string? q, int? limit) =>
            Results.Ok(PlaceIndex.Shared.Search(q, Math.Clamp(limit ?? 8, 1, 20))
                .Select(p => new PlaceDto(p.Label, p.Name, p.Region, p.Country, p.CountryCode, p.Lat, p.Lon, p.TimeZone))
                .ToList()));

        var areas = app.MapGroup("/api/areas");

        areas.MapGet("/", async (LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return UserErrors.NoLibrary();
            await using var db = session.CreateDbContext();
            return Results.Ok(await LoadAsync(db, ct));
        });

        areas.MapPost("/", async (AreaInput input, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return UserErrors.NoLibrary();
            if (Validate(input, out var polygon) is { } problem) return problem;
            await using var db = session.CreateDbContext();
            var area = new Area { Name = input.Name.Trim() };
            Apply(area, input, polygon);
            db.Areas.Add(area);
            await db.SaveChangesAsync(ct);
            await LocationUpdater.ResolveAllAsync(db, ct);
            return Results.Ok((await LoadAsync(db, ct)).First(a => a.Id == area.Id));
        });

        areas.MapPut("/{id:guid}", async (Guid id, AreaInput input, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return UserErrors.NoLibrary();
            if (Validate(input, out var polygon) is { } problem) return problem;
            await using var db = session.CreateDbContext();
            var area = await db.Areas.FirstOrDefaultAsync(a => a.Id == id, ct);
            if (area is null) return UserErrors.Gone();
            Apply(area, input, polygon);
            await db.SaveChangesAsync(ct);
            // Items placed in this area (by date or by hand) follow its new inside point.
            await db.MediaItems
                .Where(m => m.AreaId == id && m.LocationSource == LocationSource.Manual)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Lat, area.CentroidLat).SetProperty(m => m.Lon, area.CentroidLon), ct);
            await LocationUpdater.ResolveAllAsync(db, ct);
            return Results.Ok((await LoadAsync(db, ct)).First(a => a.Id == id));
        });

        areas.MapDelete("/{id:guid}", async (Guid id, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return UserErrors.NoLibrary();
            await using var db = session.CreateDbContext();
            // Chapters keep existing and lose the link (SetNull); photos go back to automatic placement.
            var area = await db.Areas.FirstOrDefaultAsync(a => a.Id == id, ct);
            if (area is null) return UserErrors.Gone();
            await db.Chapters.Where(c => c.AreaId == id).ExecuteUpdateAsync(s => s.SetProperty(c => c.AreaId, (Guid?)null), ct);
            db.Areas.Remove(area);
            await db.SaveChangesAsync(ct);
            await LocationUpdater.ReleaseAreaAsync(db, id, ct);
            await LocationUpdater.ResolveAllAsync(db, ct);
            return Results.NoContent();
        });

        // "Place in area…" from the Inbox. AreaId null puts the items back to automatic placement.
        app.MapPost("/api/media/place", async (PlaceInArea input, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return UserErrors.NoLibrary();
            if (input.Ids is not { Count: > 0 }) return UserErrors.Problem("No photos were picked.", "Select photos first.");
            await using var db = session.CreateDbContext();
            var items = await db.MediaItems.Where(m => input.Ids.Contains(m.Id)).ToListAsync(ct);
            if (input.AreaId is { } areaId)
            {
                var area = await db.Areas.AsNoTracking().FirstOrDefaultAsync(a => a.Id == areaId, ct);
                if (area is null) return UserErrors.Problem("That area is no longer on the map.", "Refresh the page and pick the area again.");
                // Exact GPS beats a hand-picked area; leave those alone.
                foreach (var m in items.Where(m => m.LocationSource is not (LocationSource.Exif or LocationSource.Takeout or LocationSource.Track)))
                {
                    LocationResolver.PlaceManually(m, area);
                }
            }
            else
            {
                foreach (var m in items.Where(m => m.LocationSource == LocationSource.Manual))
                {
                    (m.LocationSource, m.Lat, m.Lon, m.AreaId) = (LocationSource.None, null, null, null);
                }
            }
            await db.SaveChangesAsync(ct);
            await LocationUpdater.ResolveAllAsync(db, ct);
            return Results.Ok(await CoverageAsync(db, ct));
        });

        app.MapGet("/api/media/coverage", async (LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return UserErrors.NoLibrary();
            await using var db = session.CreateDbContext();
            return Results.Ok(await CoverageAsync(db, ct));
        });

        return app;
    }

    internal static async Task<Coverage> CoverageAsync(JourneyDbContext db, CancellationToken ct)
    {
        var counts = await db.MediaItems.AsNoTracking().Where(m => !m.Hidden)
            .GroupBy(m => m.LocationSource).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        int Count(params LocationSource[] s) => counts.Where(c => s.Contains(c.Key)).Sum(c => c.Count);
        return new Coverage(
            Count(LocationSource.Exif, LocationSource.Takeout, LocationSource.Track),
            Count(LocationSource.AreaByDate),
            Count(LocationSource.Manual),
            Count(LocationSource.None));
    }

    private static IResult? Validate(AreaInput input, out GeoPolygon polygon)
    {
        polygon = null!;
        if (string.IsNullOrWhiteSpace(input.Name)) return UserErrors.Problem("This area needs a name.", "Type the name people use for it.");
        if (input.Name.Trim().Length > 200) return UserErrors.Problem("That name is too long.", "Keep it under 200 characters.");
        if (input.Color is { } c && !HexColor().IsMatch(c)) return UserErrors.Problem("That color couldn't be used.", "Pick one of the colors shown.");
        if (!GeoPolygon.TryParse(input.PolygonGeoJson, out polygon, out var why)) return UserErrors.Problem(why, "Draw the area's outline on the map.");
        return null;
    }

    private static void Apply(Area area, AreaInput input, GeoPolygon polygon)
    {
        area.Name = input.Name.Trim();
        area.Color = (input.Color ?? area.Color ?? DefaultColor).ToUpperInvariant();
        area.PolygonGeoJson = polygon.ToGeoJson();
        var inside = polygon.InsidePoint();
        area.CentroidLat = Math.Round(inside.Lat, 6);
        area.CentroidLon = Math.Round(inside.Lon, 6);
    }

    private static async Task<List<AreaDto>> LoadAsync(JourneyDbContext db, CancellationToken ct)
    {
        var areas = await db.Areas.AsNoTracking().OrderBy(a => a.Name).ToListAsync(ct);
        var chapters = await db.Chapters.AsNoTracking().Where(c => c.AreaId != null)
            .OrderBy(c => c.StartDate).Select(c => new { c.Id, c.AreaId }).ToListAsync(ct);
        var photos = await db.MediaItems.AsNoTracking().Where(m => m.AreaId != null && !m.Hidden)
            .GroupBy(m => m.AreaId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key!.Value, g => g.Count, ct);
        return areas.Select(a => new AreaDto(a.Id, a.Name, a.Color ?? DefaultColor, a.PolygonGeoJson ?? "",
            a.CentroidLat ?? 0, a.CentroidLon ?? 0,
            chapters.Where(c => c.AreaId == a.Id).Select(c => c.Id).ToList(),
            photos.GetValueOrDefault(a.Id))).ToList();
    }
}
