using Journey.Core.Domain;
using Journey.Core.Geo;
using Journey.Data;
using Microsoft.EntityFrameworkCore;

namespace Journey.Ingest.Import;

/// <summary>
/// Re-runs AreaByDate placement for every item whose location is automatic (ARCHITECTURE.md §7).
/// Called after imports and whenever areas or chapters change; items with GPS, Takeout or manual
/// locations are never loaded, let alone changed.
/// </summary>
public static class LocationUpdater
{
    public static async Task<int> ResolveAllAsync(JourneyDbContext db, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var journey = await db.Journeys.AsNoTracking().FirstOrDefaultAsync(ct);
        if (journey is null) return 0;

        var resolver = new LocationResolver(
            await db.Chapters.AsNoTracking().ToListAsync(ct),
            await db.Areas.AsNoTracking().ToListAsync(ct),
            new JourneyCalendar(journey.StartDate, journey.TimeZoneId));

        var items = await db.MediaItems
            .Where(m => m.LocationSource == LocationSource.None || m.LocationSource == LocationSource.AreaByDate)
            .ToListAsync(ct);
        var changed = items.Count(resolver.Resolve);
        if (changed > 0) await db.SaveChangesAsync(ct);
        return changed;
    }

    /// <summary>When an area is deleted, items placed there by hand go back to automatic placement.</summary>
    public static async Task ReleaseAreaAsync(JourneyDbContext db, Guid areaId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        await db.MediaItems
            .Where(m => m.AreaId == areaId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.LocationSource, LocationSource.None)
                .SetProperty(m => m.Lat, (double?)null)
                .SetProperty(m => m.Lon, (double?)null)
                .SetProperty(m => m.AreaId, (Guid?)null), ct);
    }
}
