using System.Buffers.Binary;
using System.Text;

namespace Journey.Export;

/// <summary>
/// Copies a voice note without its metadata (title, recorder, place names, GPS), so an exported
/// site can't leak where it was recorded. The sound itself is copied untouched:
/// <list type="bullet">
/// <item>MP4/M4A/MOV: every <c>udta</c>, <c>meta</c> and <c>uuid</c> box (where Apple and others keep
/// location and XMP) is turned into a <c>free</c> box of the same size and zeroed. Nothing moves, so
/// the sample offsets stay valid.</item>
/// <item>MP3: ID3v2 tags at the start and the ID3v1 tag at the end are dropped.</item>
/// <item>WAV: only the <c>fmt </c>, <c>fact</c> and <c>data</c> chunks are kept.</item>
/// </list>
/// </summary>
public static class AudioMetadata
{
    private static readonly HashSet<string> Mp4 = new(StringComparer.OrdinalIgnoreCase) { ".m4a", ".mp4", ".mov", ".m4v" };
    private static readonly HashSet<string> BlankedBoxes = new(StringComparer.Ordinal) { "udta", "meta", "uuid" };
    private static readonly HashSet<string> ContainerBoxes = new(StringComparer.Ordinal) { "moov", "trak", "mdia", "minf", "edts" };

    public static bool CanStrip(string extension) =>
        Mp4.Contains(extension) || extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase) || extension.Equals(".wav", StringComparison.OrdinalIgnoreCase);

    /// <summary>Writes a metadata-free copy of <paramref name="source"/> to <paramref name="dest"/>.</summary>
    /// <exception cref="InvalidDataException">The file isn't a well-formed file of its kind.</exception>
    public static void Strip(string source, string dest)
    {
        var ext = Path.GetExtension(source);
        if (Mp4.Contains(ext))
        {
            File.Copy(source, dest, overwrite: true);
            using var fs = new FileStream(dest, FileMode.Open, FileAccess.ReadWrite);
            BlankBoxes(fs, 0, fs.Length, depth: 0);
        }
        else if (ext.Equals(".mp3", StringComparison.OrdinalIgnoreCase))
        {
            StripMp3(source, dest);
        }
        else if (ext.Equals(".wav", StringComparison.OrdinalIgnoreCase))
        {
            StripWav(source, dest);
        }
        else
        {
            throw new InvalidDataException($"Can't remove metadata from {ext} files.");
        }
    }

    private static void BlankBoxes(FileStream fs, long start, long end, int depth)
    {
        if (depth > 8)
        {
            return;
        }

        Span<byte> header = stackalloc byte[16];
        var pos = start;
        while (pos + 8 <= end)
        {
            fs.Position = pos;
            fs.ReadExactly(header[..8]);
            long size = BinaryPrimitives.ReadUInt32BigEndian(header);
            var type = Encoding.ASCII.GetString(header.Slice(4, 4));
            var headerSize = 8;
            if (size == 1)
            {
                fs.ReadExactly(header.Slice(8, 8));
                size = (long)BinaryPrimitives.ReadUInt64BigEndian(header[8..]);
                headerSize = 16;
            }
            else if (size == 0)
            {
                size = end - pos;
            }

            if (size < headerSize || pos + size > end)
            {
                throw new InvalidDataException("The voice note's file structure is damaged.");
            }

            if (BlankedBoxes.Contains(type))
            {
                fs.Position = pos + 4;
                fs.Write("free"u8);
                fs.Position = pos + headerSize;
                var zeros = new byte[Math.Min(size - headerSize, 1 << 16)];
                for (var left = size - headerSize; left > 0; left -= zeros.Length)
                {
                    fs.Write(zeros, 0, (int)Math.Min(left, zeros.Length));
                }
            }
            else if (ContainerBoxes.Contains(type))
            {
                BlankBoxes(fs, pos + headerSize, pos + size, depth + 1);
            }

            pos += size;
        }
    }

    private static void StripMp3(string source, string dest)
    {
        var bytes = File.ReadAllBytes(source);
        var start = 0;
        // Several ID3v2 tags can follow each other.
        while (bytes.Length - start >= 10 && bytes[start] == 'I' && bytes[start + 1] == 'D' && bytes[start + 2] == '3')
        {
            var size = (bytes[start + 6] & 0x7f) << 21 | (bytes[start + 7] & 0x7f) << 14 | (bytes[start + 8] & 0x7f) << 7 | (bytes[start + 9] & 0x7f);
            var footer = (bytes[start + 5] & 0x10) != 0 ? 10 : 0;
            start += 10 + size + footer;
        }

        var end = bytes.Length;
        if (end - start >= 128 && bytes[end - 128] == 'T' && bytes[end - 127] == 'A' && bytes[end - 126] == 'G')
        {
            end -= 128;
        }

        if (start >= end)
        {
            throw new InvalidDataException("The voice note has no sound in it.");
        }

        using var output = File.Create(dest);
        output.Write(bytes, start, end - start);
    }

    private static void StripWav(string source, string dest)
    {
        var bytes = File.ReadAllBytes(source);
        if (bytes.Length < 12 || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" || Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE")
        {
            throw new InvalidDataException("The voice note isn't a WAV file.");
        }

        using var body = new MemoryStream();
        var pos = 12;
        while (pos + 8 <= bytes.Length)
        {
            var id = Encoding.ASCII.GetString(bytes, pos, 4);
            var size = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(pos + 4)), (uint)(bytes.Length - pos - 8));
            var padded = size + (size & 1);
            if (id is "fmt " or "fact" or "data")
            {
                body.Write(bytes, pos, Math.Min(8 + padded, bytes.Length - pos));
            }

            pos += 8 + padded;
        }

        using var output = File.Create(dest);
        Span<byte> header = stackalloc byte[12];
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], (uint)(body.Length + 4));
        "WAVE"u8.CopyTo(header[8..]);
        output.Write(header);
        body.Position = 0;
        body.CopyTo(output);
    }
}
