using ImageMagick;
using Journey.Ingest.Images;
using Journey.Ingest.Metadata;

namespace Journey.Ingest.Tests;

/// <summary>Spike (docs/decisions/002): Magick.NET decodes HEIC and writes a stripped JPEG thumbnail.</summary>
public sealed class MagickSpikeTests : IDisposable
{
    private readonly string _out = Path.Combine(Path.GetTempPath(), "journey-tests", "magick-" + Guid.NewGuid().ToString("N"));

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    public void Dispose()
    {
        try { Directory.Delete(_out, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Heic_is_readable() => Assert.True(DerivedImageWriter.CanReadHeic());

    [Fact]
    public void Heic_to_jpeg_thumbnail_strips_metadata()
    {
        var source = Fixture("sample-gps.heic");
        var before = File.ReadAllBytes(source);
        var dest = Path.Combine(_out, "thumb.jpg");

        var (w, h) = DerivedImageWriter.WriteJpeg(source, dest, DerivedImageWriter.ThumbEdge);

        Assert.Equal((400, 300), (w, h));
        using var thumb = new MagickImage(dest);
        Assert.Equal(MagickFormat.Jpeg, thumb.Format);
        Assert.Null(thumb.GetExifProfile());
        Assert.Null(MediaMetadataReader.Read(dest).Latitude);
        // Originals are never modified.
        Assert.Equal(before, File.ReadAllBytes(source));
    }

    [Fact]
    public void Jpeg_thumbnail_is_auto_oriented()
    {
        var dest = Path.Combine(_out, "rotated.jpg");
        var (w, h) = DerivedImageWriter.WriteJpeg(Fixture("sample-gps.jpg"), dest, DerivedImageWriter.ThumbEdge);
        // Stored 1600x1200 with Orientation=6 -> displays portrait.
        Assert.Equal((300, 400), (w, h));
    }

    [Fact]
    public void Small_images_are_not_upscaled()
    {
        var dest = Path.Combine(_out, "small.jpg");
        var (w, h) = DerivedImageWriter.WriteJpeg(Fixture("sample-nometa.jpg"), dest, DerivedImageWriter.WebEdge);
        Assert.Equal((640, 480), (w, h));
    }
}
