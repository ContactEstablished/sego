using ImageMagick;
using Journey.Core.Domain;
using Journey.Core.Library;

namespace Journey.Ingest.Images;

public enum DerivedSize { Thumb, Web }

/// <summary>
/// Thumbnail (400px) and web (2048px) JPEGs for a photo, at derived/thumb/{id}.jpg and
/// derived/web/{id}.jpg. Upright, sRGB, metadata (incl. GPS) stripped. Originals are only read.
/// </summary>
public static class DerivedImages
{
    private static readonly Lock[] Stripes = Enumerable.Range(0, 32).Select(_ => new Lock()).ToArray();

    public static string RelativePath(Guid mediaId, DerivedSize size) =>
        $"derived/{(size == DerivedSize.Thumb ? "thumb" : "web")}/{mediaId:N}.jpg";

    public static string AbsolutePath(string libraryRoot, Guid mediaId, DerivedSize size) =>
        LibraryLayout.ToAbsolute(libraryRoot, RelativePath(mediaId, size));

    public static bool CanDerive(MediaItem item) => item.Kind == MediaKind.Photo;

    public static bool Exists(string libraryRoot, Guid mediaId) =>
        File.Exists(AbsolutePath(libraryRoot, mediaId, DerivedSize.Thumb)) &&
        File.Exists(AbsolutePath(libraryRoot, mediaId, DerivedSize.Web));

    /// <summary>
    /// Makes whichever derived images are missing. Decodes the original once.
    /// Returns the upright pixel size of the original, or null when nothing had to be made.
    /// Throws <see cref="MagickException"/> for files ImageMagick can't decode.
    /// </summary>
    public static (int Width, int Height)? Ensure(string libraryRoot, MediaItem item)
    {
        if (!CanDerive(item))
        {
            return null;
        }

        var thumb = AbsolutePath(libraryRoot, item.Id, DerivedSize.Thumb);
        var web = AbsolutePath(libraryRoot, item.Id, DerivedSize.Web);
        lock (Stripes[(item.Id.GetHashCode() & 0x7fffffff) % Stripes.Length])
        {
            if (File.Exists(thumb) && File.Exists(web))
            {
                return null;
            }

            using var image = new MagickImage(LibraryLayout.ToAbsolute(libraryRoot, item.RelativePath));
            image.AutoOrient();
            var size = ((int)image.Width, (int)image.Height);
            image.Strip();
            image.ColorSpace = ColorSpace.sRGB;
            image.Format = MagickFormat.Jpeg;
            image.Quality = 82;

            Fit(image, DerivedImageWriter.WebEdge);
            Write(image, web);
            Fit(image, DerivedImageWriter.ThumbEdge);
            Write(image, thumb);
            return size;
        }
    }

    private static void Fit(MagickImage image, int maxEdge)
    {
        if (image.Width > maxEdge || image.Height > maxEdge)
        {
            image.Thumbnail(new MagickGeometry((uint)maxEdge, (uint)maxEdge));
        }
    }

    private static void Write(MagickImage image, string dest)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        var tmp = dest + ".tmp";
        image.Write(tmp);
        File.Move(tmp, dest, overwrite: true);
    }
}
