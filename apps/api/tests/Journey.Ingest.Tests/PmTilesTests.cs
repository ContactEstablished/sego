using Journey.Ingest.Maps;

namespace Journey.Ingest.Tests;

public class TileIdTests
{
    [Fact]
    public void Matches_the_spec_for_the_first_levels()
    {
        Assert.Equal(0UL, TileIds.FromZxy(0, 0, 0));
        Assert.Equal(1UL, TileIds.FromZxy(1, 0, 0));
        Assert.Equal(2UL, TileIds.FromZxy(1, 0, 1));
        Assert.Equal(3UL, TileIds.FromZxy(1, 1, 1));
        Assert.Equal(4UL, TileIds.FromZxy(1, 1, 0));
        Assert.Equal(5UL, TileIds.FromZxy(2, 0, 0));
        // From the PMTiles reference tests.
        Assert.Equal(19078479UL, TileIds.FromZxy(12, 3423, 1763));
    }

    [Fact]
    public void Round_trips_across_zooms()
    {
        var rng = new Random(7);
        for (var i = 0; i < 2000; i++)
        {
            var z = rng.Next(0, 18);
            var n = 1u << z;
            var (x, y) = ((uint)rng.NextInt64(n), (uint)rng.NextInt64(n));
            Assert.Equal((z, x, y), TileIds.ToZxy(TileIds.FromZxy(z, x, y)));
        }
    }
}

public class PmTilesExtractTests
{
    [Fact]
    public async Task Extracts_a_box_with_exactly_the_right_tiles()
    {
        using var tmp = new TempDir();
        var world = TestMaps.WriteWorld(tmp.Path, maxZoom: 9); // > 16 KB root → leaf directories
        var source = new FileRangeSource(world);
        var box = new GeoBox(10, 10, 11, 11);

        var plan = await PmTilesExtractor.PlanAsync(source, box, 0, 9, CancellationToken.None);
        Assert.Equal(9, plan.MaxZoomAvailable);
        Assert.True(plan.BytesUpTo[9] > plan.BytesUpTo[5]);

        var outPath = Path.Combine(tmp.Path, "city.pmtiles");
        var reports = new List<ExtractProgress>();
        await using (var fs = File.Create(outPath))
        {
            await PmTilesExtractor.WriteAsync(source, plan, 8, fs, new SyncProgress(reports.Add), CancellationToken.None);
        }
        Assert.Equal(reports[^1].BytesTotal, reports[^1].BytesDone);

        // Read the cut-out back: the header describes the box, and each tile holds its own content.
        var local = new FileRangeSource(outPath);
        var head = PmHeader.Read(await local.ReadAsync(0, PmHeader.Size, CancellationToken.None));
        Assert.Equal((0, 8), (head.MinZoom, head.MaxZoom));
        Assert.Equal(100_000_000, head.MinLonE7);
        Assert.Equal("{\"name\":\"test\"}", System.Text.Encoding.UTF8.GetString(await local.ReadAsync((long)head.MetadataOffset, (long)head.MetadataLength, CancellationToken.None)));

        var again = await PmTilesExtractor.PlanAsync(local, box, 0, 9, CancellationToken.None);
        Assert.Equal(plan.TilesUpTo(8), again.TilesUpTo(8));
        var (x, y) = TileIds.TileAt(8, 10.5, 10.5);
        var entry = again.EntriesAt(8).Single(e => e.TileId == TileIds.FromZxy(8, x, y));
        var tile = await local.ReadAsync((long)head.TileDataOffset + (long)entry.Offset, entry.Length, CancellationToken.None);
        Assert.Equal($"8/{x}/{y}", System.Text.Encoding.UTF8.GetString(tile));
    }

    [Fact]
    public async Task Reuses_cached_directories_when_the_box_changes()
    {
        using var tmp = new TempDir();
        var source = new FileRangeSource(TestMaps.WriteWorld(tmp.Path, maxZoom: 9));
        var cache = new DirectoryCache();
        await PmTilesExtractor.PlanAsync(source, new GeoBox(10, 10, 11, 11), 0, 9, CancellationToken.None, cache);
        var first = source.Requests;
        await PmTilesExtractor.PlanAsync(source, new GeoBox(10.2, 10.2, 10.9, 10.9), 0, 9, CancellationToken.None, cache);
        Assert.Equal(first, source.Requests);
    }

    [Fact]
    public async Task Picks_less_detail_to_fit_the_budget()
    {
        using var tmp = new TempDir();
        var source = new FileRangeSource(TestMaps.WriteWorld(tmp.Path, maxZoom: 7));
        var plan = await PmTilesExtractor.PlanAsync(source, new GeoBox(-60, -40, 60, 40), 0, 7, CancellationToken.None);
        Assert.Equal(7, plan.ChooseMaxZoom(long.MaxValue, 2));
        Assert.Equal(5, plan.ChooseMaxZoom(plan.BytesUpTo[5], 2));
        Assert.Equal(2, plan.ChooseMaxZoom(1, 2)); // never below the floor; the caller decides it doesn't fit

        // A wide box at low zoom crosses many identical "ocean" tiles: each is stored once.
        var outPath = Path.Combine(tmp.Path, "wide.pmtiles");
        await using (var fs = File.Create(outPath))
        {
            await PmTilesExtractor.WriteAsync(source, plan, 2, fs, null, CancellationToken.None);
        }
        var head = PmHeader.Read(await new FileRangeSource(outPath).ReadAsync(0, PmHeader.Size, CancellationToken.None));
        Assert.True(head.TileContents < head.AddressedTiles);
    }

    [Fact]
    public void Rejects_files_that_are_not_pmtiles()
    {
        var ex = Assert.Throws<InvalidDataException>(() => PmHeader.Read(new byte[200]));
        Assert.Contains("PMTiles", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Picks_the_newest_build_with_a_supported_version()
    {
        MapBuild[] builds =
        [
            new("20261201.pmtiles", 10, "4.15.2", null),
            new("20261205.pmtiles", 10, "5.0.0", null),
            new("20261203.pmtiles", 10, "4.15.2", null),
            new("20261204.pmtiles", 0, "4.15.2", null),
        ];
        Assert.Equal("20261203", MapBuilds.Pick(builds, 4)!.Name);
        Assert.Null(MapBuilds.Pick(builds, 3));
    }

    private sealed class SyncProgress(Action<ExtractProgress> report) : IProgress<ExtractProgress>
    {
        public void Report(ExtractProgress value) => report(value);
    }
}
