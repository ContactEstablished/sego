namespace Journey.Core.Domain;

/// <summary>Which files the library accepts, by extension. Anything else is skipped with a plain reason.</summary>
public static class MediaTypes
{
    private static readonly Dictionary<string, (MediaKind Kind, string Mime)> ByExtension =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = (MediaKind.Photo, "image/jpeg"),
            [".jpeg"] = (MediaKind.Photo, "image/jpeg"),
            [".png"] = (MediaKind.Photo, "image/png"),
            [".heic"] = (MediaKind.Photo, "image/heic"),
            [".heif"] = (MediaKind.Photo, "image/heif"),
            [".webp"] = (MediaKind.Photo, "image/webp"),
            [".gif"] = (MediaKind.Photo, "image/gif"),
            [".tif"] = (MediaKind.Photo, "image/tiff"),
            [".tiff"] = (MediaKind.Photo, "image/tiff"),
            [".mp4"] = (MediaKind.Video, "video/mp4"),
            [".mov"] = (MediaKind.Video, "video/quicktime"),
            [".m4v"] = (MediaKind.Video, "video/x-m4v"),
            [".m4a"] = (MediaKind.Audio, "audio/mp4"),
            [".mp3"] = (MediaKind.Audio, "audio/mpeg"),
            [".wav"] = (MediaKind.Audio, "audio/wav"),
        };

    public static bool TryGet(string path, out MediaKind kind, out string mimeType)
    {
        if (ByExtension.TryGetValue(Path.GetExtension(path), out var hit))
        {
            (kind, mimeType) = hit;
            return true;
        }

        kind = default;
        mimeType = "application/octet-stream";
        return false;
    }

    public static bool IsSupported(string path) => ByExtension.ContainsKey(Path.GetExtension(path));

    public static string MimeFor(string path) => TryGet(path, out _, out var mime) ? mime : "application/octet-stream";

    /// <summary>A file extension for a MIME type we accept (email attachments without a usable name), or null.</summary>
    public static string? ExtensionFor(string? mimeType)
    {
        if (string.IsNullOrEmpty(mimeType))
        {
            return null;
        }

        return mimeType.ToLowerInvariant() switch
        {
            "image/jpg" or "image/pjpeg" => ".jpg",
            "audio/x-m4a" or "audio/m4a" => ".m4a",
            "audio/mp3" => ".mp3",
            "audio/x-wav" or "audio/wave" => ".wav",
            var m => ByExtension.FirstOrDefault(kv => kv.Value.Mime == m).Key,
        };
    }

    /// <summary>Letters arrive as saved emails.</summary>
    public static bool IsEmail(string path) => string.Equals(Path.GetExtension(path), ".eml", StringComparison.OrdinalIgnoreCase);
}
