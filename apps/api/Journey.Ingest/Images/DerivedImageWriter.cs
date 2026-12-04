using ImageMagick;

namespace Journey.Ingest.Images;

/// <summary>Writes derived images (thumbnails, web sizes). Originals are only ever read.</summary>
public static class DerivedImageWriter
{
    public const int ThumbEdge = 400;
    public const int WebEdge = 2048;

    /// <summary>Reads any supported image (JPEG, HEIC, PNG…), auto-orients, fits within <paramref name="maxEdge"/>,
    /// strips all metadata (EXIF/GPS/XMP) and writes a JPEG.</summary>
    public static (int Width, int Height) WriteJpeg(string sourcePath, string destPath, int maxEdge, int quality = 82)
    {
        using var image = new MagickImage(sourcePath);
        image.AutoOrient();
        if (image.Width > maxEdge || image.Height > maxEdge)
        {
            image.Thumbnail(new MagickGeometry((uint)maxEdge, (uint)maxEdge));
        }

        image.Strip();
        image.Quality = (uint)quality;
        image.Format = MagickFormat.Jpeg;
        image.ColorSpace = ColorSpace.sRGB;

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destPath))!);
        var tmp = destPath + ".tmp";
        image.Write(tmp);
        File.Move(tmp, destPath, overwrite: true);
        return ((int)image.Width, (int)image.Height);
    }

    public static bool CanReadHeic() => MagickFormatInfo.Create(MagickFormat.Heic)?.SupportsReading == true;
}
