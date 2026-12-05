using System.Net;
using System.Net.Http.Headers;

namespace Journey.Ingest.Maps;

/// <summary>
/// Reads byte ranges of a PMTiles archive (a remote build, or a local file). A range that runs past
/// the end of the file returns the bytes that exist (small archives are shorter than the 16 KB head).
/// </summary>
public interface IRangeSource
{
    Task<byte[]> ReadAsync(long offset, long length, CancellationToken ct);
}

public sealed class HttpRangeSource(HttpClient http, Uri url) : IRangeSource
{
    public Uri Url { get; } = url;

    public async Task<byte[]> ReadAsync(long offset, long length, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, Url);
        req.Headers.Range = new RangeHeaderValue(offset, offset + length - 1);
        using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (res.StatusCode != HttpStatusCode.PartialContent)
        {
            throw new HttpRequestException($"The map server answered {(int)res.StatusCode} instead of sending part of the file.", null, res.StatusCode);
        }
        var bytes = await res.Content.ReadAsByteArrayAsync(ct);
        var atEnd = res.Content.Headers.ContentRange?.Length is { } total && offset + bytes.Length == total;
        if (bytes.Length != length && !atEnd)
        {
            throw new HttpRequestException("The map download was cut short.");
        }
        return bytes;
    }
}

public sealed class FileRangeSource(string path) : IRangeSource
{
    public long Requests { get; private set; }

    public async Task<byte[]> ReadAsync(long offset, long length, CancellationToken ct)
    {
        Requests++;
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, useAsync: true);
        fs.Position = offset;
        var buf = new byte[Math.Max(0, Math.Min(length, fs.Length - offset))];
        await fs.ReadExactlyAsync(buf, ct);
        return buf;
    }
}

/// <summary>What a cut-out would contain, worked out from the source's directories only.</summary>
public sealed class ExtractPlan
{
    internal ExtractPlan(PmHeader source, byte[] metadata, GeoBox box, int minZoom, List<PmEntry>[] byZoom)
    {
        Source = source;
        Metadata = metadata;
        Box = box;
        MinZoom = minZoom;
        ByZoom = byZoom;
        BytesUpTo = new long[byZoom.Length];
        var seen = new HashSet<ulong>();
        long total = 0;
        for (var z = 0; z < byZoom.Length; z++)
        {
            foreach (var e in byZoom[z])
            {
                if (seen.Add(e.Offset)) total += e.Length;
            }
            BytesUpTo[z] = total;
        }
    }

    public PmHeader Source { get; }
    public GeoBox Box { get; }
    public int MinZoom { get; }
    internal byte[] Metadata { get; }
    /// <summary>Tile entries (source offsets, run length 1) per zoom level.</summary>
    internal List<PmEntry>[] ByZoom { get; }
    /// <summary>Tile bytes for zooms 0..z (identical tiles counted once).</summary>
    public long[] BytesUpTo { get; }
    public int MaxZoomAvailable => ByZoom.Length - 1;

    public int TilesUpTo(int z) => ByZoom.Take(z + 1).Sum(l => l.Count);

    /// <summary>The tile entries found at one zoom level (source offsets).</summary>
    public IReadOnlyList<PmEntry> EntriesAt(int z) => ByZoom[z];

    /// <summary>The most detailed zoom whose download fits the budget (never below <paramref name="floor"/>).</summary>
    public int ChooseMaxZoom(long budgetBytes, int floor)
    {
        var best = Math.Min(floor, MaxZoomAvailable);
        for (var z = 0; z <= MaxZoomAvailable; z++)
        {
            if (BytesUpTo[z] <= budgetBytes) best = Math.Max(best, z);
        }
        return best;
    }
}

/// <summary>Directories already read from one source, so a new box can be planned without downloading them again.</summary>
public sealed class DirectoryCache
{
    internal byte[]? Head { get; set; }
    internal byte[]? Metadata { get; set; }
    internal List<PmEntry>? Root { get; set; }
    internal Dictionary<ulong, List<PmEntry>> Leaves { get; } = [];
}

public readonly record struct ExtractProgress(long BytesDone, long BytesTotal);

/// <summary>
/// Cuts a box out of a (huge, remote) PMTiles archive with HTTP range requests and writes a small
/// standalone archive. Same result as `pmtiles extract --bbox --maxzoom`, without shipping the CLI.
/// </summary>
public static class PmTilesExtractor
{
    /// <summary>Gaps smaller than this between needed tiles are downloaded instead of split into another request.</summary>
    private const long MergeGap = 128 * 1024;
    private const long MaxRequest = 8 * 1024 * 1024;
    private const int Parallel = 4;

    public static async Task<ExtractPlan> PlanAsync(IRangeSource src, GeoBox box, int minZoom, int maxZoom, CancellationToken ct, DirectoryCache? cache = null)
    {
        box = box.Validated();
        cache ??= new DirectoryCache();
        var head = cache.Head ??= await src.ReadAsync(0, 16384, ct);
        var header = PmHeader.Read(head);
        maxZoom = Math.Min(maxZoom, header.MaxZoom);
        minZoom = Math.Max(minZoom, header.MinZoom);

        // Wanted tile ids, sorted, with their zoom.
        var wanted = new List<ulong>();
        for (var z = minZoom; z <= maxZoom; z++)
        {
            var (x0, y0) = TileIds.TileAt(z, box.MinLon, box.MaxLat);
            var (x1, y1) = TileIds.TileAt(z, box.MaxLon, box.MinLat);
            for (var x = x0; x <= x1; x++)
            {
                for (var y = y0; y <= y1; y++) wanted.Add(TileIds.FromZxy(z, x, y));
            }
        }
        wanted.Sort();

        var rootBytes = header.RootOffset + header.RootLength <= (ulong)head.Length
            ? head.AsSpan((int)header.RootOffset, (int)header.RootLength).ToArray()
            : await src.ReadAsync((long)header.RootOffset, (long)header.RootLength, ct);
        var metadata = cache.Metadata ??= header.MetadataLength == 0 ? [] : await src.ReadAsync((long)header.MetadataOffset, (long)header.MetadataLength, ct);

        var found = new List<PmEntry>();
        cache.Root ??= PmDirectory.Deserialize(rootBytes, header.InternalCompression);
        await CollectAsync(src, header, cache, cache.Root, wanted, found, depth: 0, ct);

        var byZoom = new List<PmEntry>[maxZoom + 1];
        for (var z = 0; z <= maxZoom; z++) byZoom[z] = [];
        foreach (var e in found) byZoom[TileIds.ToZxy(e.TileId).Z].Add(e);
        return new ExtractPlan(header, metadata, box, minZoom, byZoom);
    }

    /// <summary>Finds the entries for the wanted ids in a directory, fetching the leaf directories that cover them.</summary>
    private static async Task CollectAsync(IRangeSource src, PmHeader h, DirectoryCache cache, List<PmEntry> dir, List<ulong> wanted, List<PmEntry> found, int depth, CancellationToken ct)
    {
        if (depth > 4) throw new InvalidDataException("The map file's directories are nested too deeply.");
        var leaves = new List<(PmEntry Entry, int From, int To)>();
        var w = 0;
        for (var i = 0; i < dir.Count && w < wanted.Count; i++)
        {
            var e = dir[i];
            var end = e.RunLength == 0
                ? (i + 1 < dir.Count ? dir[i + 1].TileId : ulong.MaxValue)
                : e.TileId + e.RunLength;
            while (w < wanted.Count && wanted[w] < e.TileId) w++;
            var from = w;
            while (w < wanted.Count && wanted[w] < end) w++;
            if (w == from) continue;
            if (e.RunLength == 0)
            {
                leaves.Add((e, from, w));
            }
            else
            {
                for (var k = from; k < w; k++) found.Add(new PmEntry(wanted[k], e.Offset, e.Length, 1));
            }
        }

        // Leaf directories sit next to each other; fetch the ones not seen yet together.
        var missing = leaves.Where(l => !cache.Leaves.ContainsKey(l.Entry.Offset)).Select(l => ((long)l.Entry.Offset, (long)l.Entry.Length)).Distinct().ToList();
        foreach (var group in MergeRanges(missing))
        {
            var bytes = await src.ReadAsync((long)h.LeafOffset + group.Start, group.Length, ct);
            foreach (var (offset, length) in missing.Where(m => m.Item1 >= group.Start && m.Item1 < group.Start + group.Length))
            {
                var slice = bytes.AsSpan((int)(offset - group.Start), (int)length).ToArray();
                cache.Leaves[(ulong)offset] = PmDirectory.Deserialize(slice, h.InternalCompression);
            }
        }
        foreach (var l in leaves)
        {
            await CollectAsync(src, h, cache, cache.Leaves[l.Entry.Offset], wanted.GetRange(l.From, l.To - l.From), found, depth + 1, ct);
        }
    }

    /// <summary>Downloads the tiles for zooms up to <paramref name="maxZoom"/> and writes a standalone archive.</summary>
    public static async Task WriteAsync(IRangeSource src, ExtractPlan plan, int maxZoom, Stream output, IProgress<ExtractProgress>? progress, CancellationToken ct)
    {
        maxZoom = Math.Min(maxZoom, plan.MaxZoomAvailable);
        var entries = plan.ByZoom.Take(maxZoom + 1).SelectMany(l => l).OrderBy(e => e.TileId).ToList();
        if (entries.Count == 0) throw new InvalidOperationException("There's no map data inside that box.");

        // Unique source blobs in file order; identical tiles (e.g. open sea) share one copy.
        var blobs = entries.Select(e => (Offset: (long)e.Offset, Length: (long)e.Length)).Distinct().OrderBy(b => b.Offset).ToList();
        var total = blobs.Sum(b => b.Length);
        var newOffset = new Dictionary<long, long>(blobs.Count);

        var dataPath = Path.GetTempFileName();
        try
        {
            long done = 0;
            await using (var data = new FileStream(dataPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 16, useAsync: true))
            {
                var requests = MergeRanges(blobs);
                var next = 0; // blobs and requests are both in file order
                // Download a few ranges at a time, but write them in order.
                for (var i = 0; i < requests.Count; i += Parallel)
                {
                    var batch = requests.Skip(i).Take(Parallel).ToList();
                    var bodies = await Task.WhenAll(batch.Select(r => src.ReadAsync((long)plan.Source.TileDataOffset + r.Start, r.Length, ct)));
                    for (var j = 0; j < batch.Count; j++)
                    {
                        var r = batch[j];
                        for (; next < blobs.Count && blobs[next].Offset + blobs[next].Length <= r.Start + r.Length; next++)
                        {
                            var b = blobs[next];
                            newOffset[b.Offset] = data.Position;
                            await data.WriteAsync(bodies[j].AsMemory((int)(b.Offset - r.Start), (int)b.Length), ct);
                            done += b.Length;
                        }
                    }
                    progress?.Report(new ExtractProgress(done, total));
                }
                if (next != blobs.Count) throw new InvalidDataException("Some map tiles weren't downloaded.");
            }

            var outEntries = new List<PmEntry>(entries.Count);
            foreach (var e in entries)
            {
                var o = (ulong)newOffset[(long)e.Offset];
                var last = outEntries.Count - 1;
                if (last >= 0 && outEntries[last].Offset == o && outEntries[last].TileId + outEntries[last].RunLength == e.TileId)
                {
                    outEntries[last] = outEntries[last] with { RunLength = outEntries[last].RunLength + 1 };
                }
                else
                {
                    outEntries.Add(new PmEntry(e.TileId, o, e.Length, 1));
                }
            }

            var dataLength = new FileInfo(dataPath).Length;
            var clustered = true;
            for (var i = 1; i < outEntries.Count; i++)
            {
                var prev = outEntries[i - 1];
                var cur = outEntries[i];
                if (cur.Offset > prev.Offset && cur.Offset != prev.Offset + prev.Length) clustered = false;
            }

            var center = (plan.Box.CenterLon, plan.Box.CenterLat);
            await PmTilesWriter.WriteAsync(output, plan.Source with
            {
                Clustered = clustered,
                MinZoom = (byte)plan.MinZoom,
                MaxZoom = (byte)maxZoom,
                MinLonE7 = E7(plan.Box.MinLon), MinLatE7 = E7(plan.Box.MinLat),
                MaxLonE7 = E7(plan.Box.MaxLon), MaxLatE7 = E7(plan.Box.MaxLat),
                CenterZoom = (byte)Math.Clamp(maxZoom - 2, plan.MinZoom, maxZoom),
                CenterLonE7 = E7(center.CenterLon), CenterLatE7 = E7(center.CenterLat),
                AddressedTiles = (ulong)entries.Count,
                TileEntries = (ulong)outEntries.Count,
                TileContents = (ulong)newOffset.Count,
            }, outEntries, plan.Metadata, dataPath, dataLength, ct);
        }
        finally
        {
            File.Delete(dataPath);
        }
    }

    internal static int E7(double deg) => (int)Math.Round(deg * 10_000_000);

    internal static List<(long Start, long Length)> MergeRanges(List<(long Offset, long Length)> parts)
    {
        var sorted = parts.OrderBy(p => p.Offset).ToList();
        var result = new List<(long Start, long Length)>();
        foreach (var (offset, length) in sorted)
        {
            if (result.Count > 0)
            {
                var (s, l) = result[^1];
                var end = s + l;
                if (offset <= end + MergeGap && Math.Max(end, offset + length) - s <= MaxRequest)
                {
                    result[^1] = (s, Math.Max(end, offset + length) - s);
                    continue;
                }
            }
            result.Add((offset, length));
        }
        return result;
    }
}

/// <summary>Writes a PMTiles v3 archive: header, root directory, metadata, leaf directories, tile data.</summary>
public static class PmTilesWriter
{
    private const int RootBudget = 16384 - PmHeader.Size;

    public static async Task WriteAsync(Stream output, PmHeader template, List<PmEntry> entries, byte[] metadata, string tileDataPath, long tileDataLength, CancellationToken ct)
    {
        var compression = template.InternalCompression == PmCompression.Unknown ? PmCompression.Gzip : template.InternalCompression;
        var (root, leaves) = BuildDirectories(entries, compression);

        ulong at = PmHeader.Size;
        var header = template with
        {
            InternalCompression = compression,
            RootOffset = at, RootLength = (ulong)root.Length,
            MetadataOffset = at + (ulong)root.Length, MetadataLength = (ulong)metadata.Length,
            LeafOffset = at + (ulong)root.Length + (ulong)metadata.Length, LeafLength = (ulong)leaves.Length,
            TileDataOffset = at + (ulong)root.Length + (ulong)metadata.Length + (ulong)leaves.Length,
            TileDataLength = (ulong)tileDataLength,
        };
        await output.WriteAsync(header.ToBytes(), ct);
        await output.WriteAsync(root, ct);
        await output.WriteAsync(metadata, ct);
        await output.WriteAsync(leaves, ct);
        await using var data = File.OpenRead(tileDataPath);
        await data.CopyToAsync(output, ct);
        await output.FlushAsync(ct);
    }

    internal static (byte[] Root, byte[] Leaves) BuildDirectories(List<PmEntry> entries, PmCompression compression)
    {
        var root = PmDirectory.Serialize(entries, compression);
        if (root.Length <= RootBudget) return (root, []);

        for (var leafSize = 4096; ; leafSize *= 2)
        {
            using var leafBytes = new MemoryStream();
            var rootEntries = new List<PmEntry>();
            for (var i = 0; i < entries.Count; i += leafSize)
            {
                var chunk = entries.GetRange(i, Math.Min(leafSize, entries.Count - i));
                var bytes = PmDirectory.Serialize(chunk, compression);
                rootEntries.Add(new PmEntry(chunk[0].TileId, (ulong)leafBytes.Position, (uint)bytes.Length, 0));
                leafBytes.Write(bytes);
            }
            root = PmDirectory.Serialize(rootEntries, compression);
            if (root.Length <= RootBudget) return (root, leafBytes.ToArray());
        }
    }
}
