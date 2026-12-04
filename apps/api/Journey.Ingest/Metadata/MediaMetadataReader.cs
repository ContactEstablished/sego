using System.Globalization;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.QuickTime;

namespace Journey.Ingest.Metadata;

/// <summary>Reads capture time and GPS from JPEG, HEIC/HEIF, PNG and (later) video files.</summary>
public static class MediaMetadataReader
{
    public static MediaMetadata Read(string path)
    {
        using var stream = File.OpenRead(path);
        return Read(stream);
    }

    public static MediaMetadata Read(Stream stream)
    {
        IReadOnlyList<MetadataExtractor.Directory> dirs;
        try
        {
            dirs = ImageMetadataReader.ReadMetadata(stream);
        }
        catch (ImageProcessingException)
        {
            return new MediaMetadata(null, null, null, null, null, null, null, null);
        }

        var subIfd = dirs.OfType<ExifSubIfdDirectory>().FirstOrDefault();
        var ifd0 = dirs.OfType<ExifIfd0Directory>().FirstOrDefault();

        // Capture time: DateTimeOriginal (local wall-clock time) + OffsetTimeOriginal ("+02:00") when present.
        DateTime? local = null;
        if (subIfd?.TryGetDateTime(ExifDirectoryBase.TagDateTimeOriginal, out var dto) == true)
        {
            local = DateTime.SpecifyKind(dto, DateTimeKind.Unspecified);
        }
        else if (ifd0?.TryGetDateTime(ExifDirectoryBase.TagDateTime, out var dt) == true)
        {
            local = DateTime.SpecifyKind(dt, DateTimeKind.Unspecified);
        }

        int? offsetMinutes = ParseOffset(subIfd?.GetDescription(ExifDirectoryBase.TagTimeZoneOriginal))
                             ?? ParseOffset(subIfd?.GetDescription(ExifDirectoryBase.TagTimeZone));

        DateTime? utc = null;
        if (local is { } l && offsetMinutes is { } off)
        {
            utc = DateTime.SpecifyKind(l.AddMinutes(-off), DateTimeKind.Utc);
        }
        else if (local is null)
        {
            // QuickTime/MP4 creation time is stored in UTC.
            var qt = dirs.OfType<QuickTimeMovieHeaderDirectory>().FirstOrDefault();
            if (qt?.TryGetDateTime(QuickTimeMovieHeaderDirectory.TagCreated, out var created) == true && created.Year > 1970)
            {
                utc = DateTime.SpecifyKind(created, DateTimeKind.Utc);
            }
        }

        double? lat = null, lon = null;
        var gps = dirs.OfType<GpsDirectory>().FirstOrDefault();
        if (gps?.TryGetGeoLocation(out var geo) == true && !(geo.Latitude == 0 && geo.Longitude == 0))
        {
            lat = geo.Latitude;
            lon = geo.Longitude;
        }

        int? width = null, height = null;
        if (subIfd?.TryGetInt32(ExifDirectoryBase.TagExifImageWidth, out var w) == true) width = w;
        if (subIfd?.TryGetInt32(ExifDirectoryBase.TagExifImageHeight, out var h) == true) height = h;

        return new MediaMetadata(utc, offsetMinutes, local, lat, lon, width, height, ifd0?.GetDescription(ExifDirectoryBase.TagModel));
    }

    /// <summary>Parses EXIF offsets like "+02:00" or "-05:30" into minutes.</summary>
    public static int? ParseOffset(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length < 6)
        {
            return null;
        }

        var sign = value[0] switch { '+' => 1, '-' => -1, _ => 0 };
        if (sign == 0 ||
            !int.TryParse(value.AsSpan(1, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var hh) ||
            !int.TryParse(value.AsSpan(4, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var mm))
        {
            return null;
        }

        return sign * ((hh * 60) + mm);
    }
}
