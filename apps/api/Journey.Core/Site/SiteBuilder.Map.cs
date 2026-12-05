using Journey.Core.Domain;
using Journey.Core.Geo;

namespace Journey.Core.Site;

public sealed partial class SiteBuilder
{
    /// <summary>
    /// The Map page. Privacy (PRODUCT_SPEC §8): exact locations are coarsened to ~1 km cells; items
    /// placed by area are only counted on their area; nothing marks a home.
    /// </summary>
    public SiteMap Map()
    {
        var located = _visibleMedia.Values.Where(m => m.Kind is MediaKind.Photo or MediaKind.Video).ToList();

        var clusters = located
            .Where(m => IsExact(m.LocationSource) && m.Lat is not null && m.Lon is not null)
            .Select(m => (Media: m, Cell: GeoPrivacy.Coarsen(m.Lat!.Value, m.Lon!.Value), Chapter: ChapterOf(m)))
            .GroupBy(x => (x.Cell, x.Chapter))
            .Select(g =>
            {
                var items = g.OrderBy(x => x.Media.TakenAtUtc).Select(x => x.Media).ToList();
                var cover = items.FirstOrDefault(m => m.Kind == MediaKind.Photo) ?? items[0];
                return new SitePhotoCluster(g.Key.Cell.Lat, g.Key.Cell.Lon, g.Key.Chapter,
                    items.Count(m => m.Kind == MediaKind.Photo), items.Count(m => m.Kind == MediaKind.Video), ToSite(cover));
            })
            .OrderBy(c => c.Lat).ThenBy(c => c.Lon)
            .ToList();

        var areas = _areas.Values
            .Where(a => a.CentroidLat is not null && a.CentroidLon is not null && !string.IsNullOrEmpty(a.PolygonGeoJson))
            .Select(a => new SiteArea(
                a.Id, a.Name, a.Color ?? "#C2410C", a.PolygonGeoJson!, a.CentroidLat!.Value, a.CentroidLon!.Value,
                _in.Chapters.Where(c => c.AreaId == a.Id).OrderBy(c => c.StartDate).Select(c => c.Id).ToList(),
                located.Where(m => m.AreaId == a.Id && !IsExact(m.LocationSource))
                    .GroupBy(ChapterOf)
                    .Select(g => new SiteAreaCount(g.Key, g.Count(m => m.Kind == MediaKind.Photo), g.Count(m => m.Kind == MediaKind.Video)))
                    .ToList()))
            .OrderBy(a => a.Name, StringComparer.CurrentCulture)
            .ToList();

        var letters = _letters
            .Select(x => (x.Letter, x.Key, Chapter: x.Letter.ChapterId ?? ChapterLookup.Covering(_in.Chapters, x.Letter.PDayDate)?.Id))
            .Select(x => (x.Letter, x.Key, x.Chapter, Area: AreaOfChapter(x.Chapter)))
            .Where(x => x.Area is not null)
            .Select(x => new SiteMapLetter(x.Key, x.Letter.WeekNumber, x.Letter.Title, x.Letter.PDayDate, x.Chapter, x.Area!.Id))
            .ToList();

        var hallmarks = _hallmarks.Where(h => h.Starred).Select(MapHallmark).OfType<SiteMapHallmark>().OrderBy(h => h.Date).ToList();

        // Scrubber bars: everything visible in each chapter, whether or not it has a place on the map.
        var letterChapters = _letters.Select(x => x.Letter.ChapterId ?? ChapterLookup.Covering(_in.Chapters, x.Letter.PDayDate)?.Id).ToList();
        var photoChapters = located.Where(m => m.Kind == MediaKind.Photo).Select(ChapterOf).ToList();
        var stats = _in.Chapters.Select(c => new SiteChapterStat(
                c.Id,
                photoChapters.Count(id => id == c.Id),
                letterChapters.Count(id => id == c.Id),
                _hallmarks.Count(h => h.Starred && (h.ChapterId ?? ChapterLookup.Covering(_in.Chapters, h.Date)?.Id) == c.Id)))
            .ToList();

        var maps = _in.Maps ?? [];
        SiteMapFile? File(MapFileKind kind) => maps.Where(f => f.Kind == kind).OrderByDescending(f => f.DownloadedAtUtc)
            .Select(f => new SiteMapFile(f.Id, f.Kind, f.MinLon, f.MinLat, f.MaxLon, f.MaxLat, f.MaxZoom)).FirstOrDefault();

        return new SiteMap(Journey, _chapters, stats, areas, clusters, hallmarks, letters, Route(),
            File(MapFileKind.City), File(MapFileKind.Overview), _in.Journey.MainCityLat, _in.Journey.MainCityLon);
    }

    private static bool IsExact(LocationSource s) => s is LocationSource.Exif or LocationSource.Takeout or LocationSource.Track;

    private Guid? ChapterOf(MediaItem m) =>
        m.TakenAtUtc is { } utc ? ChapterLookup.Covering(_in.Chapters, DateOnly.FromDateTime(_calendar.ToLocal(utc)))?.Id : null;

    private Area? AreaOfChapter(Guid? chapterId) =>
        chapterId is { } id && _in.Chapters.FirstOrDefault(c => c.Id == id)?.AreaId is { } aid && _areas.TryGetValue(aid, out var a)
            && a.CentroidLat is not null ? a : null;

    /// <summary>Where a starred hallmark goes: its photos' (coarsened) place, else the area it happened in.</summary>
    private SiteMapHallmark? MapHallmark(Hallmark h)
    {
        var site = ToSite(h);
        var media = h.Media.OrderBy(m => m.SortOrder).Select(m => _visibleMedia.GetValueOrDefault(m.MediaItemId)).OfType<MediaItem>().ToList();

        LonLat? point = null;
        Area? area = null;
        if (media.FirstOrDefault(m => IsExact(m.LocationSource) && m.Lat is not null && m.Lon is not null) is { } exact)
        {
            point = GeoPrivacy.Coarsen(exact.Lat!.Value, exact.Lon!.Value);
        }
        else if (media.FirstOrDefault(m => m.AreaId is not null && _areas.ContainsKey(m.AreaId.Value)) is { } placed)
        {
            area = _areas[placed.AreaId!.Value];
        }
        area ??= AreaOfChapter(site.ChapterId);
        if (point is null && area is { CentroidLat: { } lat, CentroidLon: { } lon })
        {
            point = new LonLat(lon, lat);
        }
        if (point is not { } p) return null;
        return new SiteMapHallmark(h.Id, site.Label, h.Title, h.Date, p.Lat, p.Lon, site.ChapterId, site.LetterKey,
            site.Photos, h.Visibility, area?.Name);
    }

    /// <summary>Home → named places (e.g. training) → the mission city → home, for the whole-journey view.</summary>
    private List<SiteRoutePoint> Route()
    {
        var j = _in.Journey;
        var route = new List<SiteRoutePoint>();
        if (j.HomeLat is { } hl && j.HomeLon is { } ho)
        {
            route.Add(new SiteRoutePoint("home", j.HomeCity ?? "", hl, ho, j.StartDate, null, Planned: false));
        }

        foreach (var c in _in.Chapters.OrderBy(c => c.StartDate))
        {
            if (c.StartDate > _today) break;
            if (c.PlaceLat is { } pl && c.PlaceLon is { } po)
            {
                route.Add(new SiteRoutePoint("place", c.PlaceName ?? c.Name, pl, po, c.StartDate, c.Id, Planned: false));
            }
            else if (c.AreaId is not null && j.MainCityLat is { } ml && j.MainCityLon is { } mo && route.LastOrDefault()?.Kind != "city")
            {
                route.Add(new SiteRoutePoint("city", j.MainCity ?? "", ml, mo, c.StartDate, c.Id, Planned: false));
            }
        }

        if (route.Count > 0 && route.All(r => r.Kind != "city") && j.MainCityLat is { } cl && j.MainCityLon is { } co && j.StartDate <= _today)
        {
            route.Add(new SiteRoutePoint("city", j.MainCity ?? "", cl, co, null, null, Planned: false));
        }

        if (j.HomeLat is { } rl && j.HomeLon is { } ro && route.Count > 1)
        {
            var home = j.PlannedEndDate;
            route.Add(new SiteRoutePoint("return", j.HomeCity ?? "", rl, ro, home, null, Planned: home is null || home > _today));
        }
        return route;
    }
}
