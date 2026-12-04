using Journey.Ingest.Metadata;

namespace Journey.Ingest.Tests;

/// <summary>Spike (docs/decisions/003): MetadataExtractor reads capture time + GPS from HEIC and JPEG.</summary>
public class MetadataSpikeTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    [Fact]
    public void Heic_capture_time_offset_and_gps()
    {
        var m = MediaMetadataReader.Read(Fixture("sample-gps.heic"));

        Assert.Equal(new DateTime(2026, 3, 14, 15, 9, 26), m.TakenAtLocal);
        Assert.Equal(60, m.TakenOffsetMinutes);
        Assert.Equal(new DateTime(2026, 3, 14, 14, 9, 26, DateTimeKind.Utc), m.TakenAtUtc);
        Assert.Equal(48.858370, m.Latitude!.Value, 4);
        Assert.Equal(2.294481, m.Longitude!.Value, 4);
    }

    [Fact]
    public void Jpeg_capture_time_offset_and_southern_eastern_gps()
    {
        var m = MediaMetadataReader.Read(Fixture("sample-gps.jpg"));

        Assert.Equal(new DateTime(2025, 11, 2, 9, 41, 0), m.TakenAtLocal);
        Assert.Equal(660, m.TakenOffsetMinutes);
        Assert.Equal(new DateTime(2025, 11, 1, 22, 41, 0, DateTimeKind.Utc), m.TakenAtUtc);
        Assert.Equal(-33.856784, m.Latitude!.Value, 4);
        Assert.Equal(151.215297, m.Longitude!.Value, 4);
        Assert.Equal("Fixture Generator", m.CameraModel);
    }

    [Fact]
    public void Jpeg_without_metadata_returns_nulls()
    {
        var m = MediaMetadataReader.Read(Fixture("sample-nometa.jpg"));
        Assert.Null(m.TakenAtLocal);
        Assert.Null(m.TakenAtUtc);
        Assert.Null(m.Latitude);
    }

    [Fact]
    public void Garbage_input_does_not_throw()
    {
        using var stream = new MemoryStream([1, 2, 3, 4, 5]);
        var m = MediaMetadataReader.Read(stream);
        Assert.Null(m.TakenAtUtc);
    }

    [Theory]
    [InlineData("+02:00", 120)]
    [InlineData("-05:30", -330)]
    [InlineData("+00:00", 0)]
    [InlineData("bogus", null)]
    [InlineData(null, null)]
    public void Parses_exif_offsets(string? value, int? expected) =>
        Assert.Equal(expected, MediaMetadataReader.ParseOffset(value));
}
