namespace Journey.Core.Geo;

/// <summary>
/// Coordinates that leave the author's machine (site preview and export, both editions) are
/// snapped to the centre of a ~1 km grid cell, so a photo taken at the apartment or a member's
/// home never pins the building (PRODUCT_SPEC §8).
/// </summary>
public static class GeoPrivacy
{
    public const double CellKm = 1.0;
    private const double KmPerDegreeLat = 111.32;

    public static LonLat Coarsen(double lat, double lon)
    {
        var latStep = CellKm / KmPerDegreeLat;
        var row = Math.Floor(lat / latStep);
        var cLat = Math.Clamp((row + 0.5) * latStep, -89.9, 89.9);
        // Cells are ~1 km wide too: more degrees of longitude per cell away from the equator.
        var lonStep = latStep / Math.Max(0.05, Math.Cos(cLat * Math.PI / 180));
        var col = Math.Floor((lon + 180) / lonStep);
        var cLon = Math.Clamp(col * lonStep + lonStep / 2 - 180, -180, 180);
        return new LonLat(Math.Round(cLon, 5), Math.Round(cLat, 5));
    }
}
