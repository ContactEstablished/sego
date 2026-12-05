using System.Globalization;
using System.Text.Json;

namespace Journey.Core.Geo;

/// <summary>A point in degrees. Lon first, like GeoJSON.</summary>
public readonly record struct LonLat(double Lon, double Lat);

/// <summary>
/// An area's outline: one GeoJSON Polygon (outer ring plus optional holes), lon/lat degrees.
/// Parsing validates what the drawing tool sends so bad input never reaches the database.
/// </summary>
public sealed class GeoPolygon
{
    public const int MaxVertices = 5000;

    private GeoPolygon(IReadOnlyList<IReadOnlyList<LonLat>> rings) => Rings = rings;

    /// <summary>Rings, each closed (first point repeated at the end). Ring 0 is the outline.</summary>
    public IReadOnlyList<IReadOnlyList<LonLat>> Rings { get; }

    public IReadOnlyList<LonLat> Outer => Rings[0];

    public static GeoPolygon Parse(string geoJson)
    {
        if (!TryParse(geoJson, out var polygon, out var problem))
        {
            throw new FormatException(problem);
        }
        return polygon;
    }

    public static bool TryParse(string? geoJson, out GeoPolygon polygon, out string problem)
    {
        polygon = null!;
        problem = "That area's outline couldn't be read. Draw it again.";
        if (string.IsNullOrWhiteSpace(geoJson)) return false;
        try
        {
            using var doc = JsonDocument.Parse(geoJson);
            var root = doc.RootElement;
            // Accept a bare geometry or a Feature wrapping one.
            if (root.TryGetProperty("geometry", out var geometry)) root = geometry;
            if (!root.TryGetProperty("type", out var type) || type.GetString() != "Polygon") return false;
            if (!root.TryGetProperty("coordinates", out var coords) || coords.ValueKind != JsonValueKind.Array) return false;

            var rings = new List<IReadOnlyList<LonLat>>();
            var total = 0;
            foreach (var ringEl in coords.EnumerateArray())
            {
                var ring = new List<LonLat>();
                foreach (var p in ringEl.EnumerateArray())
                {
                    if (p.GetArrayLength() < 2) return false;
                    var lon = p[0].GetDouble();
                    var lat = p[1].GetDouble();
                    if (!double.IsFinite(lon) || !double.IsFinite(lat) || lon is < -180 or > 180 || lat is < -90 or > 90) return false;
                    ring.Add(new LonLat(lon, lat));
                }
                if (ring.Count > 0 && ring[0] != ring[^1]) ring.Add(ring[0]);
                if (ring.Count < 4)
                {
                    problem = "An area needs at least three corners.";
                    return false;
                }
                total += ring.Count;
                rings.Add(ring);
            }
            if (rings.Count == 0) return false;
            if (total > MaxVertices)
            {
                problem = "That outline has too many points. Draw it with fewer corners.";
                return false;
            }
            polygon = new GeoPolygon(rings);
            if (polygon.AreaKm2() < 1e-6)
            {
                problem = "That area is too small to see on the map. Draw it larger.";
                return false;
            }
            problem = "";
            return true;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return false;
        }
    }

    /// <summary>Normalized GeoJSON for storage (closed rings, 6 decimals ≈ 10 cm).</summary>
    public string ToGeoJson()
    {
        var c = CultureInfo.InvariantCulture;
        var rings = Rings.Select(r => "[" + string.Join(",", r.Select(p => $"[{Math.Round(p.Lon, 6).ToString(c)},{Math.Round(p.Lat, 6).ToString(c)}]")) + "]");
        return "{\"type\":\"Polygon\",\"coordinates\":[" + string.Join(",", rings) + "]}";
    }

    public (double MinLon, double MinLat, double MaxLon, double MaxLat) Bounds()
    {
        var o = Outer;
        return (o.Min(p => p.Lon), o.Min(p => p.Lat), o.Max(p => p.Lon), o.Max(p => p.Lat));
    }

    /// <summary>True when the point is inside the outline and not in a hole.</summary>
    public bool Contains(LonLat p)
    {
        if (!RingContains(Outer, p)) return false;
        for (var i = 1; i < Rings.Count; i++)
        {
            if (RingContains(Rings[i], p)) return false;
        }
        return true;
    }

    /// <summary>
    /// A point well inside the area: the centroid when it's inside (the usual case), otherwise the
    /// sampled point furthest from the edges (concave shapes like a "C" or an "L").
    /// </summary>
    public LonLat InsidePoint()
    {
        var centroid = Centroid();
        if (Contains(centroid) && EdgeDistance(centroid) > 0) return centroid;

        var (minLon, minLat, maxLon, maxLat) = Bounds();
        var best = Outer[0];
        var bestDist = -1.0;
        const int n = 40;
        for (var i = 0; i <= n; i++)
        {
            for (var j = 0; j <= n; j++)
            {
                var p = new LonLat(minLon + (maxLon - minLon) * i / n, minLat + (maxLat - minLat) * j / n);
                if (!Contains(p)) continue;
                var d = EdgeDistance(p);
                if (d > bestDist)
                {
                    bestDist = d;
                    best = p;
                }
            }
        }
        return bestDist >= 0 ? best : Outer[0];
    }

    /// <summary>Area in km² (local equirectangular approximation; fine at city scale).</summary>
    public double AreaKm2()
    {
        var area = RingArea(Outer);
        for (var i = 1; i < Rings.Count; i++) area -= RingArea(Rings[i]);
        return Math.Abs(area);
    }

    private LonLat Centroid()
    {
        var ring = Outer;
        double a = 0, cx = 0, cy = 0;
        for (var i = 0; i < ring.Count - 1; i++)
        {
            var (x0, y0) = (ring[i].Lon, ring[i].Lat);
            var (x1, y1) = (ring[i + 1].Lon, ring[i + 1].Lat);
            var f = x0 * y1 - x1 * y0;
            a += f;
            cx += (x0 + x1) * f;
            cy += (y0 + y1) * f;
        }
        if (Math.Abs(a) < 1e-15)
        {
            return new LonLat(ring.Average(p => p.Lon), ring.Average(p => p.Lat));
        }
        return new LonLat(cx / (3 * a), cy / (3 * a));
    }

    /// <summary>Distance in km from the point to the nearest edge of any ring.</summary>
    private double EdgeDistance(LonLat p)
    {
        var kx = 111.32 * Math.Cos(p.Lat * Math.PI / 180);
        const double ky = 110.57;
        var best = double.MaxValue;
        foreach (var ring in Rings)
        {
            for (var i = 0; i < ring.Count - 1; i++)
            {
                var ax = (ring[i].Lon - p.Lon) * kx;
                var ay = (ring[i].Lat - p.Lat) * ky;
                var bx = (ring[i + 1].Lon - p.Lon) * kx;
                var by = (ring[i + 1].Lat - p.Lat) * ky;
                var dx = bx - ax;
                var dy = by - ay;
                var len2 = dx * dx + dy * dy;
                var t = len2 == 0 ? 0 : Math.Clamp(-(ax * dx + ay * dy) / len2, 0, 1);
                var x = ax + t * dx;
                var y = ay + t * dy;
                best = Math.Min(best, Math.Sqrt(x * x + y * y));
            }
        }
        return best;
    }

    private static bool RingContains(IReadOnlyList<LonLat> ring, LonLat p)
    {
        var inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            var (xi, yi) = (ring[i].Lon, ring[i].Lat);
            var (xj, yj) = (ring[j].Lon, ring[j].Lat);
            if ((yi > p.Lat) != (yj > p.Lat) && p.Lon < (xj - xi) * (p.Lat - yi) / (yj - yi) + xi)
            {
                inside = !inside;
            }
        }
        return inside;
    }

    private static double RingArea(IReadOnlyList<LonLat> ring)
    {
        var lat0 = ring.Average(p => p.Lat) * Math.PI / 180;
        var kx = 111.32 * Math.Cos(lat0);
        const double ky = 110.57;
        double a = 0;
        for (var i = 0; i < ring.Count - 1; i++)
        {
            a += ring[i].Lon * kx * ring[i + 1].Lat * ky - ring[i + 1].Lon * kx * ring[i].Lat * ky;
        }
        return a / 2;
    }
}
