using System.Buffers.Binary;
using System.Text;
using Journey.Core.Domain;
using Journey.Core.Site;
using Journey.Core.Templates;
using Journey.Export;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;

namespace Journey.Ingest.Tests;

public sealed class ExportTests : IDisposable
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateOnly Today = new(2026, 4, 15);
    private static readonly DateTime BuiltAt = new(2026, 4, 15, 12, 0, 0, DateTimeKind.Utc);

    private readonly TempDir _tmp = new();
    private string Root => _tmp.Path;

    public void Dispose() => _tmp.Dispose();

    private sealed class FakeBundle : ISiteBundle
    {
        public Dictionary<string, string> Files { get; } = new()
        {
            ["site.js"] = "/* site */",
            ["site.css"] = "/* css */",
            ["map-assets/fonts/Noto Sans Regular/0-255.pbf"] = "glyphs",
        };

        public Stream? Open(string path) => Files.TryGetValue(path, out var s) ? new MemoryStream(Encoding.UTF8.GetBytes(s)) : null;

        IEnumerable<string> ISiteBundle.Files(string folder) => Files.Keys.Where(k => k.StartsWith(folder + "/", StringComparison.Ordinal));
    }

    private MediaItem Photo(Visibility v, string name, bool hidden = false)
    {
        var item = new MediaItem
        {
            Sha256 = Guid.NewGuid().ToString("N"), RelativePath = $"originals/2026/04/{name}.jpg", OriginalFileName = $"{name}.jpg",
            MimeType = "image/jpeg", Kind = MediaKind.Photo, Visibility = v, Hidden = hidden,
            TakenAtUtc = new DateTime(2026, 4, 12, 12, 0, 0, DateTimeKind.Utc),
        };
        var path = Path.Combine(Root, "originals", "2026", "04", $"{name}.jpg");
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Copy(Fixture("sample-gps.jpg"), path, overwrite: true);
        return item;
    }

    private MediaItem Voice(string name, byte[] bytes, string ext)
    {
        var path = Path.Combine(Root, "originals", "2026", "04", name + ext);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return new MediaItem
        {
            Sha256 = Guid.NewGuid().ToString("N"), RelativePath = $"originals/2026/04/{name}{ext}", OriginalFileName = name + ext,
            MimeType = "audio/mp4", Kind = MediaKind.Audio, Visibility = Visibility.Public,
            TakenAtUtc = new DateTime(2026, 4, 12, 13, 0, 0, DateTimeKind.Utc),
        };
    }

    private sealed record World(SiteInput Input, MediaItem Public, MediaItem Family, MediaItem Private, MediaItem Hidden, MediaItem Voice, MapFile City);

    private World Build()
    {
        var pub = Photo(Visibility.Public, "public");
        var fam = Photo(Visibility.Family, "family");
        var priv = Photo(Visibility.Private, "private");
        var hidden = Photo(Visibility.Public, "hidden", hidden: true);
        var voice = Voice("voice", M4aWithLocation(), ".m4a");
        var shy = new Person { DisplayName = "Shy Companion", HideNameInPublic = true };
        var t1 = new Chapter { Kind = ChapterKind.Transfer, Number = 1, Name = "Transfer 1", StartDate = new(2026, 3, 30), EndDate = new(2026, 5, 10) };
        t1.People.Add(new ChapterPerson { ChapterId = t1.Id, PersonId = shy.Id, Role = ChapterPersonRole.Companion });

        var letter = new Letter
        {
            WeekNumber = 15, PDayDate = new(2026, 4, 13), Title = "Rain <and> tamales", Visibility = Visibility.Public,
            BodyMarkdown = $"Hola!\n\n{MediaReferences.Token(pub.Id)}\n\n{MediaReferences.Token(fam.Id)}\n\n{MediaReferences.Token(priv.Id)}",
        };
        letter.Media.Add(new LetterMedia { MediaItemId = voice.Id, SortOrder = 0, Role = LetterMediaRole.Gallery });
        var familyLetter = new Letter { WeekNumber = 14, PDayDate = new(2026, 4, 6), Title = "Only for family", Visibility = Visibility.Family };

        var cityFile = Path.Combine(Root, "maps", "city-20260401.pmtiles");
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(cityFile)!);
        File.WriteAllBytes(cityFile, new byte[1000]);
        var city = new MapFile
        {
            Kind = MapFileKind.City, RelativePath = "maps/city-20260401.pmtiles", MinLon = -9.2, MinLat = 38.7, MaxLon = -9.1, MaxLat = 38.8,
            MaxZoom = 15, SourceBuild = "20260401", SchemaVersion = "4",
        };

        var journey = new JourneyInfo
        {
            TemplateKey = "mission", PersonName = "Test Person", JourneyName = "Test Journey",
            StartDate = new(2026, 1, 5), PlannedEndDate = new(2028, 1, 4), TimeZoneId = "UTC",
        };
        var input = new SiteInput(journey, new TemplateCatalog().Find("mission"), [t1], [shy], [letter, familyLetter], [],
            [pub, fam, priv, hidden, voice], [], [city]);
        return new World(input, pub, fam, priv, hidden, voice, city);
    }

    private ExportRequest Request(World w, Edition edition, ExportTarget target = ExportTarget.Folder, IReadOnlyList<StaticMapImage>? images = null) =>
        new(Root, w.Input, edition, target, Today, BuiltAt, "keepsake", new FakeBundle(), images ?? [], "Footsteps", "0.1.0");

    private static string Read(string folder, string path) => File.ReadAllText(Path.Combine(folder, path));

    [Fact]
    public async Task Family_export_has_the_site_and_only_family_and_public_media_without_metadata()
    {
        var w = Build();
        var result = await SiteExporter.ExportAsync(Request(w, Edition.Family), null, Ct);
        var dir = result.Folder;

        Assert.Equal($"family-{BuiltAt.ToLocalTime():yyyy-MM-dd}", result.FolderName);
        foreach (var f in new[] { "index.html", "site.js", "site.css", "data/journey.js", "data/letters/15.js", "data/letters/14.js", "CREDITS.txt", SiteExporter.ManifestName })
        {
            Assert.True(File.Exists(Path.Combine(dir, f)), f);
        }

        Assert.True(File.Exists(Path.Combine(dir, "media", "t", $"{w.Public.Id:D}.jpg")));
        Assert.True(File.Exists(Path.Combine(dir, "media", "w", $"{w.Family.Id:D}.jpg")));
        Assert.False(File.Exists(Path.Combine(dir, "media", "w", $"{w.Private.Id:D}.jpg")));
        Assert.False(File.Exists(Path.Combine(dir, "media", "w", $"{w.Hidden.Id:D}.jpg")));
        Assert.False(System.IO.Directory.Exists(Path.Combine(dir, "originals")));

        // Every exported photo has had its EXIF (and GPS) removed.
        foreach (var jpg in System.IO.Directory.EnumerateFiles(Path.Combine(dir, "media"), "*.jpg", SearchOption.AllDirectories))
        {
            var dirs = ImageMetadataReader.ReadMetadata(jpg);
            Assert.Empty(dirs.OfType<GpsDirectory>());
            Assert.Empty(dirs.OfType<ExifIfd0Directory>());
        }

        var data = Read(dir, "data/journey.js");
        Assert.StartsWith("window.__JOURNEY__ = {", data);
        Assert.DoesNotContain(Root.Replace("\\", "\\\\", StringComparison.Ordinal), data);
        Assert.DoesNotContain("originals/", data);
        Assert.DoesNotContain("<and>", data); // escaped, so letter text can't close a tag or a script
        Assert.Contains("Rain \\u003Cand\\u003E tamales", data);
        Assert.Contains("Only for family", data);
        Assert.Contains("Shy Companion", data);
        Assert.DoesNotContain(w.Private.Id.ToString("D"), data);

        // The voice note is there, without the place it was recorded.
        var voice = Path.Combine(dir, "media", "a", $"{w.Voice.Id:D}.m4a");
        Assert.True(File.Exists(voice));
        Assert.DoesNotContain("+40.1234-105.5678", Encoding.ASCII.GetString(File.ReadAllBytes(voice)));

        Assert.Contains("data-theme=\"keepsake\"", Read(dir, "index.html"));
        Assert.Equal(2, result.Manifest.Photos);
        Assert.Equal(1, result.Manifest.VoiceNotes);
        Assert.False(result.Manifest.ZoomableMap); // a folder can't use it
        Assert.False(System.IO.Directory.Exists(Path.Combine(dir, ".building")));
    }

    [Fact]
    public async Task Public_export_drops_family_items_and_hidden_names()
    {
        var w = Build();
        var dir = (await SiteExporter.ExportAsync(Request(w, Edition.Public), null, Ct)).Folder;

        Assert.True(File.Exists(Path.Combine(dir, "media", "w", $"{w.Public.Id:D}.jpg")));
        Assert.False(File.Exists(Path.Combine(dir, "media", "w", $"{w.Family.Id:D}.jpg")));
        Assert.False(File.Exists(Path.Combine(dir, "data", "letters", "14.js")));
        var data = Read(dir, "data/journey.js");
        Assert.DoesNotContain("Only for family", data);
        Assert.DoesNotContain("Shy Companion", data);
        Assert.DoesNotContain(w.Family.Id.ToString("D"), data);
        Assert.DoesNotContain(w.Family.Id.ToString("D"), Read(dir, "data/letters/15.js"));
    }

    [Fact]
    public async Task Website_export_carries_the_zoomable_map_and_its_fonts_and_the_picture()
    {
        var w = Build();
        var picture = Path.Combine(Root, "derived", "maps", "city-keepsake.jpg");
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(picture)!);
        File.Copy(Fixture("sample-nometa.jpg"), picture);
        StaticMapImage[] images = [new(MapFileKind.City, w.City.Id, "keepsake", "derived/maps/city-keepsake.jpg", -9.2, 38.7, -9.1, 38.8, 1600, 1200)];

        var web = await SiteExporter.ExportAsync(Request(w, Edition.Family, ExportTarget.Website, images), null, Ct);
        Assert.True(File.Exists(Path.Combine(web.Folder, "maps", "city.pmtiles")));
        Assert.True(File.Exists(Path.Combine(web.Folder, "maps", "city.jpg")));
        Assert.True(File.Exists(Path.Combine(web.Folder, "map-assets", "fonts", "Noto Sans Regular", "0-255.pbf")));
        Assert.Contains("\"maps/city.pmtiles\"", Read(web.Folder, "data/journey.js"));
        Assert.True(web.Manifest.ZoomableMap);
        Assert.True(web.Manifest.MapPictures);

        var folder = await SiteExporter.ExportAsync(Request(w, Edition.Public, ExportTarget.Folder, images), null, Ct);
        Assert.False(File.Exists(Path.Combine(folder.Folder, "maps", "city.pmtiles")));
        Assert.False(System.IO.Directory.Exists(Path.Combine(folder.Folder, "map-assets")));
        Assert.True(File.Exists(Path.Combine(folder.Folder, "maps", "city.jpg")));
    }

    [Fact]
    public async Task Rebuilding_the_same_day_replaces_our_folder_but_never_someone_elses()
    {
        var w = Build();
        var first = await SiteExporter.ExportAsync(Request(w, Edition.Family), null, Ct);
        File.WriteAllText(Path.Combine(first.Folder, "stale.txt"), "old");
        var second = await SiteExporter.ExportAsync(Request(w, Edition.Family), null, Ct);
        Assert.Equal(first.Folder, second.Folder);
        Assert.False(File.Exists(Path.Combine(second.Folder, "stale.txt")));

        // A folder with the same name that we didn't make is left alone.
        var publicName = Path.Combine(Root, "exports", $"public-{BuiltAt.ToLocalTime():yyyy-MM-dd}");
        System.IO.Directory.CreateDirectory(publicName);
        File.WriteAllText(Path.Combine(publicName, "mine.txt"), "keep");
        var pub = await SiteExporter.ExportAsync(Request(w, Edition.Public), null, Ct);
        Assert.Equal(publicName + "-2", pub.Folder);
        Assert.True(File.Exists(Path.Combine(publicName, "mine.txt")));
    }

    [Fact]
    public async Task Cancelling_leaves_nothing_behind()
    {
        var w = Build();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SiteExporter.ExportAsync(Request(w, Edition.Family), null, cts.Token));
        Assert.Empty(System.IO.Directory.EnumerateFileSystemEntries(Path.Combine(Root, "exports")));
    }

    [Fact]
    public async Task Missing_site_files_give_a_plain_error()
    {
        var w = Build();
        var bundle = new FakeBundle();
        bundle.Files.Remove("site.js");
        var request = Request(w, Edition.Family) with { Bundle = bundle };
        var ex = await Assert.ThrowsAsync<ExportProblemException>(() => SiteExporter.ExportAsync(request, null, Ct));
        Assert.Contains("Reinstall", ex.WhatToDo);
        Assert.Empty(System.IO.Directory.EnumerateFileSystemEntries(Path.Combine(Root, "exports")));
    }

    // ---- Voice note metadata ----

    private static byte[] Box(string type, params byte[][] children)
    {
        var body = children.SelectMany(c => c).ToArray();
        var box = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(box, 4);
        body.CopyTo(box, 8);
        return box;
    }

    internal static byte[] M4aWithLocation()
    {
        var location = Encoding.ASCII.GetBytes("+40.1234-105.5678/");
        var sound = Encoding.ASCII.GetBytes("SOUND-SAMPLES");
        return
        [
            .. Box("ftyp", Encoding.ASCII.GetBytes("M4A isomM4A ")),
            .. Box("moov",
                Box("mvhd", new byte[20]),
                Box("trak", Box("mdia", Box("hdlr", new byte[8])), Box("meta", location)),
                Box("udta", Box("©xyz", location)),
                Box("meta", location)),
            .. Box("mdat", sound),
        ];
    }

    [Fact]
    public void Voice_notes_lose_their_metadata_but_keep_their_sound_and_layout()
    {
        var src = Path.Combine(Root, "in.m4a");
        var dest = Path.Combine(Root, "out.m4a");
        var original = M4aWithLocation();
        File.WriteAllBytes(src, original);
        AudioMetadata.Strip(src, dest);
        var stripped = File.ReadAllBytes(dest);
        Assert.Equal(original.Length, stripped.Length); // nothing moved, so sample offsets stay valid
        var text = Encoding.Latin1.GetString(stripped);
        Assert.DoesNotContain("+40.1234", text);
        Assert.DoesNotContain("udta", text);
        Assert.Contains("SOUND-SAMPLES", text);
        Assert.Contains("mvhd", text);

        // MP3: ID3v2 at the start and ID3v1 at the end go; the frames stay.
        byte[] id3 = [(byte)'I', (byte)'D', (byte)'3', 4, 0, 0, 0, 0, 0, 10, .. Encoding.ASCII.GetBytes("Somewhere!")];
        var tag = new byte[128];
        "TAG"u8.CopyTo(tag);
        File.WriteAllBytes(src.Replace(".m4a", ".mp3", StringComparison.Ordinal), [.. id3, .. "FRAMES"u8.ToArray(), .. tag]);
        AudioMetadata.Strip(src.Replace(".m4a", ".mp3", StringComparison.Ordinal), dest + ".mp3");
        Assert.Equal("FRAMES", Encoding.ASCII.GetString(File.ReadAllBytes(dest + ".mp3")));

        // WAV: LIST (title, place…) goes; fmt and data stay, and the RIFF size is right.
        byte[] Chunk(string id, string body)
        {
            var b = Encoding.ASCII.GetBytes(body);
            var c = new byte[8 + b.Length + (b.Length & 1)];
            Encoding.ASCII.GetBytes(id).CopyTo(c, 0);
            BinaryPrimitives.WriteUInt32LittleEndian(c.AsSpan(4), (uint)b.Length);
            b.CopyTo(c, 8);
            return c;
        }

        byte[] riff = [.. "RIFF"u8.ToArray(), 0, 0, 0, 0, .. "WAVE"u8.ToArray(), .. Chunk("fmt ", "1234567890123456"), .. Chunk("LIST", "INFOplace"), .. Chunk("data", "PCM")];
        var wav = src.Replace(".m4a", ".wav", StringComparison.Ordinal);
        File.WriteAllBytes(wav, riff);
        AudioMetadata.Strip(wav, dest + ".wav");
        var outWav = File.ReadAllBytes(dest + ".wav");
        Assert.DoesNotContain("INFOplace", Encoding.ASCII.GetString(outWav));
        Assert.Contains("PCM", Encoding.ASCII.GetString(outWav));
        Assert.Equal(outWav.Length - 8, (int)BinaryPrimitives.ReadUInt32LittleEndian(outWav.AsSpan(4)));
    }
}
