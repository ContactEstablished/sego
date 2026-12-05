using Journey.Core.Domain;
using Journey.Core.Geo;
using Journey.Core.Places;
using Journey.Core.Site;
using Journey.Core.Templates;

namespace Journey.Core.Tests;

public class GeoPolygonTests
{
    internal const string Square = """{"type":"Polygon","coordinates":[[[10,10],[10.02,10],[10.02,10.02],[10,10.02],[10,10]]]}""";

    // A "C" shape: its centroid falls in the open middle, outside the area.
    internal const string CShape = """
        {"type":"Polygon","coordinates":[[[0,0],[0.03,0],[0.03,0.01],[0.01,0.01],[0.01,0.02],[0.03,0.02],[0.03,0.03],[0,0.03],[0,0]]]}
        """;

    [Fact]
    public void Parses_closes_and_normalizes_rings()
    {
        var open = """{"type":"Feature","geometry":{"type":"Polygon","coordinates":[[[10,10],[10.02,10],[10.02,10.02],[10,10.02]]]}}""";
        var p = GeoPolygon.Parse(open);
        Assert.Equal(5, p.Outer.Count);
        Assert.Equal(p.Outer[0], p.Outer[^1]);
        Assert.StartsWith("{\"type\":\"Polygon\",\"coordinates\":[[[10,10],", p.ToGeoJson(), StringComparison.Ordinal);
        Assert.InRange(p.AreaKm2(), 4.5, 5.0); // ~2.2 km x 2.2 km at 10°N
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"type":"Point","coordinates":[1,2]}""")]
    [InlineData("""{"type":"Polygon","coordinates":[[[0,0],[1,1],[0,0]]]}""")]
    [InlineData("""{"type":"Polygon","coordinates":[[[0,0],[200,0],[1,1],[0,0]]]}""")]
    public void Rejects_bad_outlines_with_a_plain_message(string json)
    {
        Assert.False(GeoPolygon.TryParse(json, out _, out var problem));
        Assert.False(string.IsNullOrWhiteSpace(problem));
    }

    [Fact]
    public void Contains_respects_holes()
    {
        var donut = GeoPolygon.Parse("""
            {"type":"Polygon","coordinates":[[[0,0],[0.04,0],[0.04,0.04],[0,0.04],[0,0]],[[0.01,0.01],[0.03,0.01],[0.03,0.03],[0.01,0.03],[0.01,0.01]]]}
            """);
        Assert.True(donut.Contains(new LonLat(0.005, 0.005)));
        Assert.False(donut.Contains(new LonLat(0.02, 0.02)));
        Assert.False(donut.Contains(new LonLat(0.05, 0.02)));
    }

    [Fact]
    public void Inside_point_is_inside_even_for_concave_shapes()
    {
        var square = GeoPolygon.Parse(Square);
        var p = square.InsidePoint();
        Assert.Equal(10.01, p.Lon, 6);
        Assert.Equal(10.01, p.Lat, 6);

        var c = GeoPolygon.Parse(CShape);
        Assert.True(c.Contains(c.InsidePoint()));
    }
}

public class GeoPrivacyTests
{
    [Fact]
    public void Nearby_points_share_a_cell_about_a_kilometre_wide()
    {
        var a = GeoPrivacy.Coarsen(19.04312, -98.20611);
        var b = GeoPrivacy.Coarsen(19.04390, -98.20650); // ~90 m away
        Assert.Equal(a, b);

        var far = GeoPrivacy.Coarsen(19.0700, -98.2061); // ~3 km north
        Assert.NotEqual(a, far);

        // The snapped point is never more than ~0.75 km (half a cell diagonal) from the real one.
        var km = Distance(19.04312, -98.20611, a.Lat, a.Lon);
        Assert.InRange(km, 0, 0.75);
    }

    [Fact]
    public void Works_far_from_the_equator_and_near_the_date_line()
    {
        var north = GeoPrivacy.Coarsen(64.1466, -21.9426);
        Assert.InRange(Distance(64.1466, -21.9426, north.Lat, north.Lon), 0, 0.75);
        var dateLine = GeoPrivacy.Coarsen(-17.7134, 179.999);
        Assert.InRange(dateLine.Lon, -180, 180);
    }

    private static double Distance(double lat1, double lon1, double lat2, double lon2)
    {
        var dLat = (lat2 - lat1) * 110.57;
        var dLon = (lon2 - lon1) * 111.32 * Math.Cos(lat1 * Math.PI / 180);
        return Math.Sqrt(dLat * dLat + dLon * dLon);
    }
}

public class LocationResolverTests
{
    private static readonly DateOnly Start = new(2026, 1, 5);

    internal static Area AreaAt(string name, double lat, double lon) =>
        new() { Name = name, Color = "#C2410C", CentroidLat = lat, CentroidLon = lon, PolygonGeoJson = GeoPolygonTests.Square };

    [Fact]
    public void Places_items_in_the_area_served_on_their_local_date()
    {
        var north = AreaAt("North", 10.01, 10.01);
        var south = AreaAt("South", 9.5, 10.01);
        var t1 = new Chapter { Kind = ChapterKind.Transfer, Number = 1, Name = "T1", StartDate = Start, EndDate = new(2026, 2, 15), AreaId = north.Id };
        var t2 = new Chapter { Kind = ChapterKind.Transfer, Number = 2, Name = "T2", StartDate = new(2026, 2, 16), AreaId = south.Id };
        var resolver = new LocationResolver([t1, t2], [north, south], new JourneyCalendar(Start, "America/Denver"));

        // 02:00 UTC on Feb 16 is still Feb 15 in Denver → transfer 1.
        var lateNight = HallmarkRulesTests.Media(Visibility.Family, taken: new DateTime(2026, 2, 16, 2, 0, 0, DateTimeKind.Utc));
        Assert.True(resolver.Resolve(lateNight));
        Assert.Equal(LocationSource.AreaByDate, lateNight.LocationSource);
        Assert.Equal(north.Id, lateNight.AreaId);
        Assert.Equal(10.01, lateNight.Lat);

        // Moving transfer 2's area changes the item on the next run.
        var later = HallmarkRulesTests.Media(Visibility.Family, taken: new DateTime(2026, 3, 1, 18, 0, 0, DateTimeKind.Utc));
        resolver.Resolve(later);
        Assert.Equal(south.Id, later.AreaId);
        t2.AreaId = null;
        Assert.True(new LocationResolver([t1, t2], [north, south], new JourneyCalendar(Start, "America/Denver")).Resolve(later));
        Assert.Equal(LocationSource.None, later.LocationSource);
        Assert.Null(later.Lat);
        Assert.Null(later.AreaId);
    }

    [Fact]
    public void Never_touches_gps_takeout_or_manual_locations()
    {
        var area = AreaAt("North", 10.01, 10.01);
        var t1 = new Chapter { Kind = ChapterKind.Transfer, Name = "T1", StartDate = Start, AreaId = area.Id };
        var resolver = new LocationResolver([t1], [area], new JourneyCalendar(Start, "UTC"));

        foreach (var source in new[] { LocationSource.Exif, LocationSource.Takeout, LocationSource.Manual })
        {
            var m = HallmarkRulesTests.Media(Visibility.Family);
            (m.LocationSource, m.Lat, m.Lon) = (source, 1, 2);
            Assert.False(resolver.Resolve(m));
            Assert.Equal((source, 1d, 2d), (m.LocationSource, m.Lat!.Value, m.Lon!.Value));
        }

        var undated = HallmarkRulesTests.Media(Visibility.Family);
        undated.TakenAtUtc = null;
        Assert.False(resolver.Resolve(undated));
        Assert.Equal(LocationSource.None, undated.LocationSource);
    }

    [Fact]
    public void Place_manually_records_the_area()
    {
        var area = AreaAt("North", 10.01, 10.01);
        var m = HallmarkRulesTests.Media(Visibility.Family);
        LocationResolver.PlaceManually(m, area);
        Assert.Equal((LocationSource.Manual, area.Id, 10.01), (m.LocationSource, m.AreaId!.Value, m.Lat!.Value));
    }
}

public class PlaceIndexTests
{
    private static readonly PlaceIndex Small = new([
        "# test",
        "Springfield\t\tIllinois\tUnited States\tUS\t39.8017\t-89.6437\t116250\tAmerica/Chicago",
        "São Paulo\tSao Paulo\tSão Paulo\tBrazil\tBR\t-23.5475\t-46.6361\t10021295\tAmerica/Sao_Paulo",
        "Springfield\t\tMissouri\tUnited States\tUS\t37.2153\t-93.2982\t166810\tAmerica/Chicago",
        "West Springfield\t\tMassachusetts\tUnited States\tUS\t42.107\t-72.6204\t28391\tAmerica/New_York",
        "Mesa\t\tArizona\tUnited States\tUS\t33.4223\t-111.8226\t508958\tAmerica/Phoenix",
    ]);

    [Fact]
    public void Exact_names_first_then_prefixes_then_word_matches()
    {
        var hits = Small.Search("springfield");
        Assert.Equal(["Springfield, Illinois, United States", "Springfield, Missouri, United States", "West Springfield, Massachusetts, United States"],
            hits.Select(h => h.Label));
    }

    [Fact]
    public void Ignores_accents_and_narrows_by_region_or_country()
    {
        Assert.Equal("São Paulo", Small.Search("sao pau").Single().Name);
        Assert.Equal("Missouri", Small.Search("Springfield, mis").Single().Region);
        Assert.Equal("Mesa", Small.Search("mesa, united").Single().Name);
        Assert.Empty(Small.Search("  "));
    }

    [Fact]
    public void Shipped_list_finds_well_known_places_offline()
    {
        var shared = PlaceIndex.Shared;
        Assert.True(shared.Count > 100_000);
        var tokyo = shared.Search("Tokyo")[0];
        Assert.Equal("JP", tokyo.CountryCode);
        Assert.InRange(tokyo.Lat, 35, 36.5);
        Assert.False(string.IsNullOrEmpty(tokyo.TimeZone));
    }
}

public class SiteMapTests
{
    private static readonly DateOnly Start = new(2026, 1, 5);

    [Fact]
    public void Map_coarsens_gps_counts_area_items_and_follows_the_edition()
    {
        var area = LocationResolverTests.AreaAt("North", 10.01, 10.01);
        var t1 = new Chapter { Kind = ChapterKind.Transfer, Number = 1, Name = "T1", StartDate = Start, AreaId = area.Id };

        var gpsPublic = HallmarkRulesTests.Media(Visibility.Public);
        (gpsPublic.LocationSource, gpsPublic.Lat, gpsPublic.Lon) = (LocationSource.Exif, 10.004321, 10.008765);
        var gpsFamily = HallmarkRulesTests.Media(Visibility.Family);
        (gpsFamily.LocationSource, gpsFamily.Lat, gpsFamily.Lon) = (LocationSource.Exif, 10.004400, 10.008800);
        var byArea = HallmarkRulesTests.Media(Visibility.Public);
        (byArea.LocationSource, byArea.Lat, byArea.Lon, byArea.AreaId) = (LocationSource.AreaByDate, 10.01, 10.01, area.Id);
        var secret = HallmarkRulesTests.Media(Visibility.Private);
        (secret.LocationSource, secret.Lat, secret.Lon) = (LocationSource.Exif, 10.0123, 10.0123);

        var baptism = new Hallmark { Type = "baptism", Date = new(2026, 3, 14), Title = "A baptism", Starred = true, Visibility = Visibility.Family };
        baptism.Media.Add(new HallmarkMedia { MediaItemId = gpsFamily.Id });
        var letter = new Letter { WeekNumber = 11, PDayDate = new(2026, 3, 16), Title = "Week 11", Visibility = Visibility.Public };

        var journey = new JourneyInfo
        {
            TemplateKey = "mission", PersonName = "Test Person", JourneyName = "Test Journey", StartDate = Start,
            PlannedEndDate = Start.AddMonths(24), TimeZoneId = "UTC",
            HomeCity = "Hometown", HomeLat = 40, HomeLon = -111, MainCity = "Big City", MainCityLat = 10.01, MainCityLon = 10.01,
        };
        var training = new Chapter { Kind = ChapterKind.Training, Name = "Training", StartDate = Start.AddDays(-42), EndDate = Start.AddDays(-1), PlaceName = "Training Town", PlaceLat = 20, PlaceLon = -100 };
        var input = new SiteInput(journey, new TemplateCatalog().Find("mission"), [training, t1], [], [letter], [baptism],
            [gpsPublic, gpsFamily, byArea, secret], [area], []);

        var family = new SiteBuilder(input, Edition.Family, new DateOnly(2026, 4, 1)).Map();
        // Both GPS photos are ~10 m apart: one cluster, snapped away from the real spot.
        var cluster = Assert.Single(family.Photos);
        Assert.Equal(2, cluster.Photos);
        Assert.NotEqual(10.004321, cluster.Lat);
        Assert.Equal(GeoPrivacy.Coarsen(10.004321, 10.008765), new LonLat(cluster.Lon, cluster.Lat));
        // The area-placed photo isn't pinned; it's counted on its area.
        Assert.Equal(1, Assert.Single(family.Areas).Counts.Sum(c => c.Photos));
        Assert.Equal([t1.Id], family.Areas[0].ChapterIds);
        var h = Assert.Single(family.Hallmarks);
        Assert.Equal((cluster.Lat, cluster.Lon), (h.Lat, h.Lon));
        Assert.Equal("11", Assert.Single(family.Letters).Key);
        Assert.Equal(["home", "place", "city", "return"], family.Route.Select(r => r.Kind));
        Assert.True(family.Route[^1].Planned);
        Assert.Equal(3, family.ChapterStats.Single(s => s.ChapterId == t1.Id).Photos);

        var pub = new SiteBuilder(input, Edition.Public, new DateOnly(2026, 4, 1)).Map();
        Assert.Equal(1, Assert.Single(pub.Photos).Photos);
        Assert.Empty(pub.Hallmarks);
        Assert.DoesNotContain(pub.Photos, p => Math.Abs(p.Lat - 10.0123) < 0.001);
    }

    [Fact]
    public void Letter_page_names_the_area_served()
    {
        var area = LocationResolverTests.AreaAt("North", 10.01, 10.01);
        var t1 = new Chapter { Kind = ChapterKind.Transfer, Number = 1, Name = "T1", StartDate = Start, AreaId = area.Id };
        var letter = new Letter { WeekNumber = 2, PDayDate = Start.AddDays(7), Title = "Week 2", Visibility = Visibility.Public };
        var journey = new JourneyInfo { TemplateKey = "mission", PersonName = "P", JourneyName = "J", StartDate = Start, TimeZoneId = "UTC" };
        var input = new SiteInput(journey, null, [t1], [], [letter], [], [], [area]);

        var page = new SiteBuilder(input, Edition.Public, Start.AddDays(10)).Letter("2");
        Assert.Equal("North", page!.Area!.Name);
    }
}
