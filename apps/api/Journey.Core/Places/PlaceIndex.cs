using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Journey.Core.Places;

public sealed record Place(string Name, string Region, string Country, string CountryCode, double Lat, double Lon, int Population, string TimeZone)
{
    /// <summary>"Puebla, Mexico" or "Mesa, Arizona, United States".</summary>
    public string Label =>
        string.Join(", ", new[] { Name, Region, Country }.Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));
}

/// <summary>
/// The offline place list (GeoNames cities1000, CC BY 4.0), so finding a city never needs the
/// internet. Largest places first; search matches the start of the name or of any word in it,
/// ignoring case and accents. "Mesa, Arizona" narrows by region or country.
/// </summary>
public sealed class PlaceIndex
{
    private static readonly Lazy<PlaceIndex> LazyShared = new(LoadEmbedded);

    private readonly Place[] _places;
    private readonly string[] _keys;
    private readonly string[] _asciiKeys;
    private readonly string[] _areaKeys;

    public PlaceIndex(IEnumerable<string> tsvLines)
    {
        var places = new List<Place>();
        var keys = new List<string>();
        var ascii = new List<string>();
        var areas = new List<string>();
        foreach (var line in tsvLines)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var f = line.Split('\t');
            if (f.Length < 9) continue;
            var place = new Place(f[0], f[2], f[3], f[4],
                double.Parse(f[5], CultureInfo.InvariantCulture), double.Parse(f[6], CultureInfo.InvariantCulture),
                int.TryParse(f[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pop) ? pop : 0, f[8]);
            places.Add(place);
            keys.Add(Normalize(f[0]));
            ascii.Add(f[1].Length > 0 ? Normalize(f[1]) : "");
            areas.Add(Normalize(f[2] + " " + f[3] + " " + f[4]));
        }
        _places = [.. places];
        _keys = [.. keys];
        _asciiKeys = [.. ascii];
        _areaKeys = [.. areas];
    }

    public static PlaceIndex Shared => LazyShared.Value;

    public int Count => _places.Length;

    public IReadOnlyList<Place> Search(string? query, int limit = 8)
    {
        var parts = (query ?? "").Split(',', 2);
        var q = Normalize(parts[0]);
        var within = parts.Length > 1 ? Normalize(parts[1]) : "";
        if (q.Length == 0) return [];

        // Buckets by match quality; inside each, the list's own order (largest first).
        var exact = new List<Place>();
        var prefix = new List<Place>();
        var word = new List<Place>();
        for (var i = 0; i < _places.Length; i++)
        {
            var score = Score(_keys[i], q);
            if (_asciiKeys[i].Length > 0) score = Math.Max(score, Score(_asciiKeys[i], q));
            if (score == 0) continue;
            if (within.Length > 0 && !WordsStartWith(_areaKeys[i], within)) continue;
            var bucket = score switch { 3 => exact, 2 => prefix, _ => word };
            if (bucket.Count < limit) bucket.Add(_places[i]);
            if (exact.Count >= limit) break;
        }
        return exact.Concat(prefix).Concat(word).Take(limit).ToList();
    }

    private static int Score(string key, string q)
    {
        if (key == q) return 3;
        if (key.StartsWith(q, StringComparison.Ordinal)) return 2;
        return WordsStartWith(key, q) ? 1 : 0;
    }

    private static bool WordsStartWith(string key, string q)
    {
        for (var at = key.IndexOf(' ', StringComparison.Ordinal); at >= 0; at = key.IndexOf(' ', at + 1))
        {
            if (string.CompareOrdinal(key, at + 1, q, 0, q.Length) == 0) return true;
        }
        return key.StartsWith(q, StringComparison.Ordinal);
    }

    /// <summary>Lower case, no accents, letters and digits separated by single spaces.</summary>
    public static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        var space = false;
        foreach (var c in s.Normalize(NormalizationForm.FormD))
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c))
            {
                if (space && sb.Length > 0) sb.Append(' ');
                sb.Append(char.ToLowerInvariant(c));
                space = false;
            }
            else
            {
                space = true;
            }
        }
        return sb.ToString();
    }

    private static PlaceIndex LoadEmbedded()
    {
        using var stream = typeof(PlaceIndex).Assembly.GetManifestResourceStream("places.tsv.gz")
            ?? throw new InvalidOperationException("places.tsv.gz is not embedded in Journey.Core.");
        using var gz = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.UTF8);
        return new PlaceIndex(ReadLines(reader));
    }

    private static IEnumerable<string> ReadLines(StreamReader reader)
    {
        while (reader.ReadLine() is { } line) yield return line;
    }
}
