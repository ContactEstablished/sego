using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Journey.Ingest.Maps;

/// <summary>PMTiles v3 compression codes (header bytes 97 and 98).</summary>
public enum PmCompression : byte { Unknown = 0, None = 1, Gzip = 2, Brotli = 3, Zstd = 4 }

/// <summary>The fixed 127-byte PMTiles v3 header. https://github.com/protomaps/PMTiles/blob/main/spec/v3/spec.md</summary>
public sealed record PmHeader
{
    public const int Size = 127;

    public ulong RootOffset { get; init; }
    public ulong RootLength { get; init; }
    public ulong MetadataOffset { get; init; }
    public ulong MetadataLength { get; init; }
    public ulong LeafOffset { get; init; }
    public ulong LeafLength { get; init; }
    public ulong TileDataOffset { get; init; }
    public ulong TileDataLength { get; init; }
    public ulong AddressedTiles { get; init; }
    public ulong TileEntries { get; init; }
    public ulong TileContents { get; init; }
    public bool Clustered { get; init; }
    public PmCompression InternalCompression { get; init; }
    public PmCompression TileCompression { get; init; }
    public byte TileType { get; init; }
    public byte MinZoom { get; init; }
    public byte MaxZoom { get; init; }
    public int MinLonE7 { get; init; }
    public int MinLatE7 { get; init; }
    public int MaxLonE7 { get; init; }
    public int MaxLatE7 { get; init; }
    public byte CenterZoom { get; init; }
    public int CenterLonE7 { get; init; }
    public int CenterLatE7 { get; init; }

    public static PmHeader Read(ReadOnlySpan<byte> b)
    {
        if (b.Length < Size || !b[..7].SequenceEqual("PMTiles"u8))
        {
            throw new InvalidDataException("This isn't a PMTiles map file.");
        }
        if (b[7] != 3)
        {
            throw new InvalidDataException($"This map file uses PMTiles version {b[7]}; only version 3 is supported.");
        }
        return new PmHeader
        {
            RootOffset = U64(b, 8), RootLength = U64(b, 16),
            MetadataOffset = U64(b, 24), MetadataLength = U64(b, 32),
            LeafOffset = U64(b, 40), LeafLength = U64(b, 48),
            TileDataOffset = U64(b, 56), TileDataLength = U64(b, 64),
            AddressedTiles = U64(b, 72), TileEntries = U64(b, 80), TileContents = U64(b, 88),
            Clustered = b[96] == 1,
            InternalCompression = (PmCompression)b[97], TileCompression = (PmCompression)b[98],
            TileType = b[99], MinZoom = b[100], MaxZoom = b[101],
            MinLonE7 = I32(b, 102), MinLatE7 = I32(b, 106), MaxLonE7 = I32(b, 110), MaxLatE7 = I32(b, 114),
            CenterZoom = b[118], CenterLonE7 = I32(b, 119), CenterLatE7 = I32(b, 123),
        };
    }

    public byte[] ToBytes()
    {
        var b = new byte[Size];
        "PMTiles"u8.CopyTo(b);
        b[7] = 3;
        W(b, 8, RootOffset); W(b, 16, RootLength);
        W(b, 24, MetadataOffset); W(b, 32, MetadataLength);
        W(b, 40, LeafOffset); W(b, 48, LeafLength);
        W(b, 56, TileDataOffset); W(b, 64, TileDataLength);
        W(b, 72, AddressedTiles); W(b, 80, TileEntries); W(b, 88, TileContents);
        b[96] = Clustered ? (byte)1 : (byte)0;
        b[97] = (byte)InternalCompression; b[98] = (byte)TileCompression;
        b[99] = TileType; b[100] = MinZoom; b[101] = MaxZoom;
        WI(b, 102, MinLonE7); WI(b, 106, MinLatE7); WI(b, 110, MaxLonE7); WI(b, 114, MaxLatE7);
        b[118] = CenterZoom; WI(b, 119, CenterLonE7); WI(b, 123, CenterLatE7);
        return b;
    }

    private static ulong U64(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadUInt64LittleEndian(b[at..]);
    private static int I32(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadInt32LittleEndian(b[at..]);
    private static void W(byte[] b, int at, ulong v) => BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(at), v);
    private static void WI(byte[] b, int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at), v);
}

/// <summary>A directory entry. RunLength 0 means a pointer to a leaf directory.</summary>
public readonly record struct PmEntry(ulong TileId, ulong Offset, uint Length, uint RunLength);

public static class PmDirectory
{
    public static List<PmEntry> Deserialize(byte[] compressed, PmCompression compression)
    {
        var raw = Decompress(compressed, compression);
        var pos = 0;
        var n = checked((int)ReadVarint(raw, ref pos));
        var ids = new ulong[n];
        var runs = new uint[n];
        var lengths = new uint[n];
        var offsets = new ulong[n];
        ulong last = 0;
        for (var i = 0; i < n; i++)
        {
            last += ReadVarint(raw, ref pos);
            ids[i] = last;
        }
        for (var i = 0; i < n; i++) runs[i] = checked((uint)ReadVarint(raw, ref pos));
        for (var i = 0; i < n; i++) lengths[i] = checked((uint)ReadVarint(raw, ref pos));
        for (var i = 0; i < n; i++)
        {
            var v = ReadVarint(raw, ref pos);
            offsets[i] = v == 0 && i > 0 ? offsets[i - 1] + lengths[i - 1] : v - 1;
        }
        var list = new List<PmEntry>(n);
        for (var i = 0; i < n; i++) list.Add(new PmEntry(ids[i], offsets[i], lengths[i], runs[i]));
        return list;
    }

    public static byte[] Serialize(IReadOnlyList<PmEntry> entries, PmCompression compression)
    {
        using var ms = new MemoryStream();
        WriteVarint(ms, (ulong)entries.Count);
        ulong last = 0;
        foreach (var e in entries)
        {
            WriteVarint(ms, e.TileId - last);
            last = e.TileId;
        }
        foreach (var e in entries) WriteVarint(ms, e.RunLength);
        foreach (var e in entries) WriteVarint(ms, e.Length);
        for (var i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            if (i > 0 && e.Offset == entries[i - 1].Offset + entries[i - 1].Length) WriteVarint(ms, 0);
            else WriteVarint(ms, e.Offset + 1);
        }
        return Compress(ms.ToArray(), compression);
    }

    internal static byte[] Decompress(byte[] data, PmCompression compression) => compression switch
    {
        PmCompression.None or PmCompression.Unknown => data,
        PmCompression.Gzip => Gunzip(data),
        _ => throw new InvalidDataException($"This map file uses {compression} compression, which isn't supported."),
    };

    internal static byte[] Compress(byte[] data, PmCompression compression)
    {
        if (compression is PmCompression.None or PmCompression.Unknown) return data;
        if (compression != PmCompression.Gzip) throw new NotSupportedException(compression.ToString());
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true)) gz.Write(data);
        return ms.ToArray();
    }

    private static byte[] Gunzip(byte[] data)
    {
        using var input = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        using var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }

    private static ulong ReadVarint(byte[] b, ref int pos)
    {
        ulong result = 0;
        var shift = 0;
        while (true)
        {
            if (pos >= b.Length) throw new InvalidDataException("A map file directory is cut short.");
            var x = b[pos++];
            result |= (ulong)(x & 0x7F) << shift;
            if ((x & 0x80) == 0) return result;
            shift += 7;
            if (shift > 63) throw new InvalidDataException("A map file directory is damaged.");
        }
    }

    private static void WriteVarint(Stream s, ulong v)
    {
        while (v >= 0x80)
        {
            s.WriteByte((byte)(v | 0x80));
            v >>= 7;
        }
        s.WriteByte((byte)v);
    }
}

/// <summary>Tile ids: tiles of lower zooms first, then a Hilbert curve within each zoom.</summary>
public static class TileIds
{
    public static ulong Base(int z) => ((1UL << (2 * z)) - 1) / 3;

    public static ulong FromZxy(int z, uint x, uint y)
    {
        if (z is < 0 or > 26) throw new ArgumentOutOfRangeException(nameof(z));
        var n = 1u << z;
        if (x >= n || y >= n) throw new ArgumentOutOfRangeException(nameof(x));
        ulong d = 0;
        for (var s = n / 2; s > 0; s /= 2)
        {
            var rx = (x & s) > 0 ? 1u : 0u;
            var ry = (y & s) > 0 ? 1u : 0u;
            d += (ulong)s * s * ((3 * rx) ^ ry);
            if (ry == 0)
            {
                if (rx == 1)
                {
                    x = s - 1 - x;
                    y = s - 1 - y;
                }
                (x, y) = (y, x);
            }
        }
        return Base(z) + d;
    }

    public static (int Z, uint X, uint Y) ToZxy(ulong id)
    {
        var z = 0;
        while (z < 27 && Base(z + 1) <= id) z++;
        var t = id - Base(z);
        var n = 1u << z;
        uint x = 0, y = 0;
        for (var s = 1u; s < n; s *= 2)
        {
            var rx = (uint)(1 & (t / 2));
            var ry = (uint)(1 & (t ^ rx));
            if (ry == 0)
            {
                if (rx == 1)
                {
                    x = s - 1 - x;
                    y = s - 1 - y;
                }
                (x, y) = (y, x);
            }
            x += s * rx;
            y += s * ry;
            t /= 4;
        }
        return (z, x, y);
    }

    /// <summary>Web-Mercator tile column/row containing a point.</summary>
    public static (uint X, uint Y) TileAt(int z, double lon, double lat)
    {
        var n = 1u << z;
        lat = Math.Clamp(lat, -85.05112878, 85.05112878);
        var x = (lon + 180.0) / 360.0 * n;
        var r = lat * Math.PI / 180.0;
        var y = (1.0 - Math.Log(Math.Tan(r) + 1.0 / Math.Cos(r)) / Math.PI) / 2.0 * n;
        return ((uint)Math.Clamp(Math.Floor(x), 0, n - 1), (uint)Math.Clamp(Math.Floor(y), 0, n - 1));
    }
}

/// <summary>A lon/lat box (degrees, WGS84).</summary>
public readonly record struct GeoBox(double MinLon, double MinLat, double MaxLon, double MaxLat)
{
    public double CenterLon => (MinLon + MaxLon) / 2;
    public double CenterLat => (MinLat + MaxLat) / 2;

    public static GeoBox Around(double lat, double lon, double halfWidthKm)
    {
        var dLat = halfWidthKm / 111.32;
        var dLon = halfWidthKm / (111.32 * Math.Max(0.05, Math.Cos(lat * Math.PI / 180)));
        return new GeoBox(
            Math.Max(-180, lon - dLon), Math.Max(-85, lat - dLat),
            Math.Min(180, lon + dLon), Math.Min(85, lat + dLat)).Validated();
    }

    public GeoBox Validated()
    {
        if (!(MinLon < MaxLon && MinLat < MaxLat) || MinLon < -180 || MaxLon > 180 || MinLat < -90 || MaxLat > 90)
        {
            throw new ArgumentException("That map area isn't a valid box.");
        }
        return this;
    }

    public override string ToString() => FormattableString.Invariant($"{MinLon:0.####},{MinLat:0.####},{MaxLon:0.####},{MaxLat:0.####}");
}

internal static class PmText
{
    public static string Mb(long bytes) => (bytes / 1024d / 1024d).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB";
    public static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s);
}
