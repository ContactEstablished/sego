using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Journey.Ingest.Maps;

/// <summary>One basemap build in the source's list (e.g. "20261205.pmtiles", version "4.15.2").</summary>
public sealed record MapBuild(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("version")] string? Version,
    [property: JsonPropertyName("uploaded")] DateTime? Uploaded)
{
    /// <summary>"20261205" from "20261205.pmtiles".</summary>
    public string Name => Key.EndsWith(".pmtiles", StringComparison.OrdinalIgnoreCase) ? Key[..^8] : Key;

    public int Major => int.TryParse((Version ?? "").Split('.')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) ? m : -1;
}

/// <summary>
/// Daily builds are only kept for a while (decisions/005), so the newest one is looked up each time
/// a map is downloaded rather than remembered.
/// </summary>
public static class MapBuilds
{
    public static async Task<MapBuild> NewestAsync(HttpClient http, Uri listUrl, int supportedMajor, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(http);
        await using var stream = await http.GetStreamAsync(listUrl, ct);
        var builds = await JsonSerializer.DeserializeAsync<List<MapBuild>>(stream, cancellationToken: ct) ?? [];
        return Pick(builds, supportedMajor)
            ?? throw new InvalidDataException("The map service doesn't list a map this version of the app can use.");
    }

    public static MapBuild? Pick(IEnumerable<MapBuild> builds, int supportedMajor) =>
        builds
            .Where(b => b.Major == supportedMajor && b.Key.EndsWith(".pmtiles", StringComparison.OrdinalIgnoreCase) && b.Size > 0)
            .OrderByDescending(b => b.Name, StringComparer.Ordinal)
            .FirstOrDefault();
}
