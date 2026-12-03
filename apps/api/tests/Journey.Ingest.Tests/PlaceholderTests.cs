namespace Journey.Ingest.Tests;

public class PlaceholderTests
{
    [Fact]
    public void Ingest_assembly_loads() => Assert.NotNull(typeof(ImageMagick.MagickImage).Assembly);
}
