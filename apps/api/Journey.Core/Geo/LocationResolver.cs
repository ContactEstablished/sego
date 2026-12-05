using Journey.Core.Domain;

namespace Journey.Core.Geo;

/// <summary>
/// Fills in locations the camera didn't record (ARCHITECTURE.md §7): an item with no GPS, Takeout
/// or manual location goes to the area of the chapter covering its capture date (journey time zone),
/// at the area's inside point, flagged approximate. Only items whose source is AreaByDate or None
/// are ever touched, so re-running after any change to areas or chapters is safe.
/// </summary>
public sealed class LocationResolver
{
    private readonly IReadOnlyList<Chapter> _chapters;
    private readonly Dictionary<Guid, Area> _areas;
    private readonly JourneyCalendar _calendar;

    public LocationResolver(IEnumerable<Chapter> chapters, IEnumerable<Area> areas, JourneyCalendar calendar)
    {
        _chapters = chapters.ToList();
        _areas = areas.Where(a => a.CentroidLat is not null && a.CentroidLon is not null).ToDictionary(a => a.Id);
        _calendar = calendar;
    }

    public static bool IsAutomatic(LocationSource source) => source is LocationSource.AreaByDate or LocationSource.None;

    /// <summary>The area an item taken at this moment belongs to, if any.</summary>
    public Area? AreaFor(DateTime takenAtUtc)
    {
        var date = DateOnly.FromDateTime(_calendar.ToLocal(takenAtUtc));
        var chapter = ChapterLookup.Covering(_chapters, date);
        return chapter?.AreaId is { } id && _areas.TryGetValue(id, out var area) ? area : null;
    }

    /// <summary>Updates the item in place. Returns true when anything changed.</summary>
    public bool Resolve(MediaItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!IsAutomatic(item.LocationSource)) return false;

        var area = item.TakenAtUtc is { } taken ? AreaFor(taken) : null;
        var (source, lat, lon, areaId) = area is null
            ? (LocationSource.None, (double?)null, (double?)null, (Guid?)null)
            : (LocationSource.AreaByDate, area.CentroidLat, area.CentroidLon, (Guid?)area.Id);

        if (item.LocationSource == source && item.Lat == lat && item.Lon == lon && item.AreaId == areaId) return false;
        item.LocationSource = source;
        item.Lat = lat;
        item.Lon = lon;
        item.AreaId = areaId;
        return true;
    }

    /// <summary>The author's "Place in area…": a manual location that automatic resolution never overwrites.</summary>
    public static void PlaceManually(MediaItem item, Area area)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(area);
        item.LocationSource = LocationSource.Manual;
        item.Lat = area.CentroidLat;
        item.Lon = area.CentroidLon;
        item.AreaId = area.Id;
    }
}
