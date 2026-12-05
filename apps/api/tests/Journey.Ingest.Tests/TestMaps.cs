using Journey.Ingest.Maps;

namespace Journey.Ingest.Tests;

/// <summary>Synthetic PMTiles archives for tests: no network, no binary fixtures.</summary>
public static class TestMaps
{
    /// <summary>A synthetic world archive: every tile of z0..maxZoom, content "z/x/y", with all z0-2 ocean tiles shared.</summary>
    public static string WriteWorld(string dir, int maxZoom)
    {
        var dataPath = Path.Combine(dir, "world.data");
        var entries = new List<PmEntry>();
        var shared = new Dictionary<string, (ulong Offset, uint Length)>();
        using (var data = File.Create(dataPath))
        {
            var tiles = new List<(ulong Id, string Content)>();
            for (var z = 0; z <= maxZoom; z++)
            {
                var n = 1u << z;
                for (uint x = 0; x < n; x++)
                for (uint y = 0; y < n; y++)
                {
                    tiles.Add((TileIds.FromZxy(z, x, y), z <= 2 && (x + y) % 2 == 0 ? "ocean" : $"{z}/{x}/{y}"));
                }
            }
            foreach (var (id, content) in tiles.OrderBy(t => t.Id))
            {
                if (!shared.TryGetValue(content, out var at))
                {
                    var bytes = System.Text.Encoding.UTF8.GetBytes(content);
                    at = ((ulong)data.Position, (uint)bytes.Length);
                    data.Write(bytes);
                    shared[content] = at;
                }
                var last = entries.Count - 1;
                if (last >= 0 && entries[last].Offset == at.Offset && entries[last].TileId + entries[last].RunLength == id)
                {
                    entries[last] = entries[last] with { RunLength = entries[last].RunLength + 1 };
                }
                else
                {
                    entries.Add(new PmEntry(id, at.Offset, at.Length, 1));
                }
            }
        }

        var path = Path.Combine(dir, "world.pmtiles");
        var header = new PmHeader
        {
            InternalCompression = PmCompression.Gzip, TileCompression = PmCompression.None, TileType = 1,
            MinZoom = 0, MaxZoom = (byte)maxZoom, MinLonE7 = -1_800_000_000, MinLatE7 = -850_000_000,
            MaxLonE7 = 1_800_000_000, MaxLatE7 = 850_000_000, Clustered = true,
        };
        using (var fs = File.Create(path))
        {
            PmTilesWriter.WriteAsync(fs, header, entries, "{\"name\":\"test\"}"u8.ToArray(), dataPath, new FileInfo(dataPath).Length, CancellationToken.None)
                .GetAwaiter().GetResult();
        }
        File.Delete(dataPath);
        return path;
    }
}
