using System.Collections;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ImageMagick;
using Journey.Core.Domain;
using Journey.Core.Library;
using Journey.Core.Site;
using Journey.Ingest.Images;

namespace Journey.Export;

/// <summary>
/// Writes the follower site for one edition into <c>exports/&lt;edition&gt;-&lt;yyyy-mm-dd&gt;/</c>
/// (ARCHITECTURE.md §9, decisions/006-export-bundle.md). Everything shown comes from
/// <see cref="SiteBuilder"/>, so the edition filter and the coordinate coarsening are the same as in the
/// preview; only media the pages reference are copied, as metadata-free web images and voice notes.
/// Originals, library paths and anything outside the edition never reach the folder.
/// </summary>
public static class SiteExporter
{
    public const string ManifestName = ".journey-export.json";
    public const int Format = 1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static async Task<ExportResult> ExportAsync(ExportRequest r, IProgress<ExportProgress>? progress, CancellationToken ct)
    {
        var site = new SiteBuilder(r.Input, r.Edition, r.Today);
        var home = site.Home();
        var timeline = site.Timeline();
        var map = site.Map();
        var letters = timeline.Letters.Select(l => site.Letter(l.Key)).OfType<SiteLetter>().ToList();

        var mediaIds = new HashSet<Guid>();
        CollectMedia(new object[] { home, timeline, map, letters }, mediaIds, 0);
        var byId = r.Input.Media.ToDictionary(m => m.Id);
        var media = mediaIds.Where(byId.ContainsKey).Select(id => byId[id]).OrderBy(m => m.Id).ToList();

        var exports = Path.Combine(r.LibraryRoot, "exports");
        Directory.CreateDirectory(exports);
        CleanStaleBuilds(exports);
        var temp = Path.Combine(exports, $".building-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);

        var maps = MapsToCopy(r, map);
        var total = media.Count + letters.Count + maps.Count + 2;
        var done = 0;
        void Step(string message) => progress?.Report(new ExportProgress(message, done, total));

        try
        {
            // 1. Photos and voice notes.
            var photos = new List<Guid>();
            var audio = new Dictionary<Guid, string>();
            var missing = 0;
            foreach (var item in media)
            {
                ct.ThrowIfCancellationRequested();
                Step($"Copying photos ({done + 1} of {media.Count})…");
                switch (item.Kind)
                {
                    case MediaKind.Photo when CopyPhoto(r.LibraryRoot, item, temp):
                        photos.Add(item.Id);
                        break;
                    case MediaKind.Audio when CopyAudio(r.LibraryRoot, item, temp) is { } path:
                        audio[item.Id] = path;
                        break;
                    case MediaKind.Video:
                        break; // no web-safe copy without a transcode yet (ROADMAP Later): counted, not shown
                    default:
                        missing++;
                        break;
                }

                done++;
            }

            // 2. Maps: the zoomable map file (websites only) and the pictures (everywhere).
            var mapFiles = new Dictionary<Guid, string>();
            var mapImages = new Dictionary<string, object>();
            foreach (var m in maps)
            {
                ct.ThrowIfCancellationRequested();
                Step("Copying the map…");
                var dest = Path.Combine(temp, m.To.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                await CopyAsync(LibraryLayout.ToAbsolute(r.LibraryRoot, m.From), dest, ct);
                if (m.Image is { } img)
                {
                    mapImages[img.Kind.ToString()] = new { url = m.To, img.West, img.South, img.East, img.North, img.Width, img.Height };
                }
                else
                {
                    mapFiles[m.FileId] = m.To;
                }

                done++;
            }

            if (mapFiles.Count > 0)
            {
                foreach (var path in r.Bundle.Files("map-assets"))
                {
                    await CopyBundleAsync(r.Bundle, path, temp, ct);
                }
            }

            // 3. Data: one file for the pages, one per letter (loaded when opened).
            Step("Writing the pages…");
            var journey = new
            {
                format = Format,
                builtAtUtc = r.BuiltAtUtc,
                appName = r.AppName,
                edition = r.Edition,
                target = r.Target,
                theme = r.Theme,
                template = r.Input.Template,
                home,
                timeline,
                map,
                photos,
                audio,
                mapFiles,
                mapImages,
            };
            WriteScript(Path.Combine(temp, "data", "journey.js"), "window.__JOURNEY__ = ", journey, ";\n");
            done++;
            foreach (var letter in letters)
            {
                ct.ThrowIfCancellationRequested();
                WriteScript(Path.Combine(temp, "data", "letters", $"{letter.Summary.Key}.js"), "window.__JOURNEY_LETTER__(", letter, ");\n");
                done++;
            }

            // 4. The site itself.
            Step("Finishing…");
            foreach (var file in new[] { "site.js", "site.css" })
            {
                if (!await CopyBundleAsync(r.Bundle, file, temp, ct))
                {
                    throw new ExportProblemException(
                        "This copy of the app is missing the files the site is made from.",
                        "Reinstall the app, then build the site again.");
                }
            }

            await File.WriteAllTextAsync(Path.Combine(temp, "index.html"), IndexHtml(home.Journey, r.Theme), ct);
            await File.WriteAllTextAsync(Path.Combine(temp, "CREDITS.txt"), Credits(r.AppName), ct);

            var files = Directory.EnumerateFiles(temp, "*", SearchOption.AllDirectories).Select(f => new FileInfo(f)).ToList();
            var manifest = new ExportManifest(
                Format, r.Edition, r.Target, r.BuiltAtUtc, r.AppVersion,
                files.Sum(f => f.Length), files.Count + 1, letters.Count, photos.Count, audio.Count, missing,
                ZoomableMap: mapFiles.Count > 0, MapPictures: mapImages.Count > 0);
            await File.WriteAllTextAsync(Path.Combine(temp, ManifestName), JsonSerializer.Serialize(manifest, Json), ct);
            done++;
            Step("Finishing…");

            var name = $"{r.Edition.ToString().ToLowerInvariant()}-{r.BuiltAtUtc.ToLocalTime():yyyy-MM-dd}";
            var final = MoveIntoPlace(temp, exports, name);
            return new ExportResult(final, Path.GetFileName(final), manifest);
        }
        catch
        {
            TryDeleteDirectory(temp);
            throw;
        }
    }

    /// <summary>Reads the manifest of an earlier export, or null when the folder isn't one of ours.</summary>
    public static ExportManifest? ReadManifest(string folder)
    {
        try
        {
            var path = Path.Combine(folder, ManifestName);
            return File.Exists(path) ? JsonSerializer.Deserialize<ExportManifest>(File.ReadAllText(path), Json) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Every media item the pages show, found by walking the site models (so new fields are never missed).</summary>
    internal static void CollectMedia(object? value, HashSet<Guid> ids, int depth)
    {
        switch (value)
        {
            case null:
                return;
            case SiteMedia m:
                ids.Add(m.Id);
                return;
            case string or ValueType:
                return;
            case IEnumerable list:
                foreach (var x in list)
                {
                    CollectMedia(x, ids, depth + 1);
                }

                return;
        }

        if (depth > 16 || value.GetType().Namespace != typeof(SiteMedia).Namespace)
        {
            return;
        }

        foreach (var p in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length == 0)
            {
                CollectMedia(p.GetValue(value), ids, depth + 1);
            }
        }
    }

    private sealed record MapCopy(Guid FileId, string From, string To, StaticMapImage? Image);

    private static List<MapCopy> MapsToCopy(ExportRequest r, SiteMap map)
    {
        var list = new List<MapCopy>();
        foreach (var file in new[] { map.City, map.Overview })
        {
            if (file is null)
            {
                continue;
            }

            var kind = file.Kind.ToString().ToLowerInvariant();
            var entity = r.Input.Maps?.FirstOrDefault(f => f.Id == file.Id);
            if (r.Target == ExportTarget.Website && entity is not null && File.Exists(LibraryLayout.ToAbsolute(r.LibraryRoot, entity.RelativePath)))
            {
                list.Add(new MapCopy(file.Id, entity.RelativePath, $"maps/{kind}.pmtiles", null));
            }

            var image = r.MapImages.FirstOrDefault(i => i.MapFileId == file.Id && i.Kind == file.Kind && i.Theme == r.Theme);
            if (image is not null && File.Exists(LibraryLayout.ToAbsolute(r.LibraryRoot, image.RelativePath)))
            {
                list.Add(new MapCopy(file.Id, image.RelativePath, $"maps/{kind}.jpg", image));
            }
        }

        return list;
    }

    private static bool CopyPhoto(string root, MediaItem item, string temp)
    {
        try
        {
            DerivedImages.Ensure(root, item);
        }
        catch (Exception ex) when (ex is MagickException or IOException or UnauthorizedAccessException)
        {
            return false; // original missing or unreadable: counted as missing
        }

        var thumb = DerivedImages.AbsolutePath(root, item.Id, DerivedSize.Thumb);
        var web = DerivedImages.AbsolutePath(root, item.Id, DerivedSize.Web);
        if (!File.Exists(thumb) || !File.Exists(web))
        {
            return false;
        }

        // Derived images are written with all metadata stripped (DerivedImages.Ensure).
        Copy(thumb, Path.Combine(temp, "media", "t", $"{item.Id:D}.jpg"));
        Copy(web, Path.Combine(temp, "media", "w", $"{item.Id:D}.jpg"));
        return true;
    }

    private static string? CopyAudio(string root, MediaItem item, string temp)
    {
        var source = LibraryLayout.ToAbsolute(root, item.RelativePath);
        var ext = Path.GetExtension(source).ToLowerInvariant();
        if (!AudioMetadata.CanStrip(ext) || !File.Exists(source))
        {
            return null;
        }

        var relative = $"media/a/{item.Id:D}{ext}";
        var dest = Path.Combine(temp, "media", "a", $"{item.Id:D}{ext}");
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        try
        {
            AudioMetadata.Strip(source, dest);
            return relative;
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException or IOException)
        {
            TryDeleteFile(dest);
            return null;
        }
    }

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Copy(from, to, overwrite: true);
    }

    private static async Task CopyAsync(string from, string to, CancellationToken ct)
    {
        await using var source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        await using var dest = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
        await source.CopyToAsync(dest, ct);
    }

    private static async Task<bool> CopyBundleAsync(ISiteBundle bundle, string path, string temp, CancellationToken ct)
    {
        await using var source = bundle.Open(path);
        if (source is null)
        {
            return false;
        }

        var dest = Path.Combine(temp, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        await using var output = File.Create(dest);
        await source.CopyToAsync(output, ct);
        return true;
    }

    /// <summary>
    /// Data goes in classic scripts, not JSON: a site opened from a folder (file://) may not fetch files.
    /// The serializer escapes &lt;, &gt;, &amp;, quotes and non-ASCII, so text from letters can't break out.
    /// </summary>
    private static void WriteScript(string path, string prefix, object value, string suffix)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, prefix + JsonSerializer.Serialize(value, Json) + suffix, new UTF8Encoding(false));
    }

    internal static string IndexHtml(SiteJourney journey, string theme)
    {
        var title = journey.SiteTitle ?? string.Join(' ', new[] { journey.PersonTitle, journey.PersonName }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var safeTheme = theme is "starlight" ? "starlight" : "keepsake";
        return $"""
            <!doctype html>
            <html lang="en" data-theme="{safeTheme}">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="robots" content="noindex, nofollow">
            <meta name="referrer" content="no-referrer">
            <title>{WebUtility.HtmlEncode(title)}</title>
            <link rel="stylesheet" href="site.css">
            </head>
            <body>
            <div id="app"></div>
            <noscript>This site needs JavaScript. Turn it on in your browser's settings, then reload the page.</noscript>
            <script src="data/journey.js"></script>
            <script src="site.js"></script>
            </body>
            </html>

            """;
    }

    private static string Credits(string appName) => $"""
        Made with {appName}.

        Map data © OpenStreetMap contributors, available under the Open Database License (ODbL):
        https://www.openstreetmap.org/copyright
        Map tiles: Protomaps (https://protomaps.com). Map display: MapLibre GL JS (BSD-3-Clause).
        Fonts (SIL Open Font License 1.1): Young Serif, Literata, Figtree, Instrument Serif,
        Instrument Sans, Noto Sans.
        Built with Vue (MIT).

        """;

    private static string MoveIntoPlace(string temp, string exports, string name)
    {
        var final = Path.Combine(exports, name);
        if (Directory.Exists(final))
        {
            // Rebuilding the same day replaces our own earlier export; a folder we didn't make is left alone.
            if (ReadManifest(final) is not null && TryDeleteDirectory(final))
            {
                Directory.Move(temp, final);
                return final;
            }

            for (var n = 2; Directory.Exists(final); n++)
            {
                final = Path.Combine(exports, $"{name}-{n}");
            }
        }

        Directory.Move(temp, final);
        return final;
    }

    private static void CleanStaleBuilds(string exports)
    {
        foreach (var dir in Directory.EnumerateDirectories(exports, ".building-*"))
        {
            if (Directory.GetLastWriteTimeUtc(dir) < DateTime.UtcNow.AddHours(-6))
            {
                TryDeleteDirectory(dir);
            }
        }
    }

    private static bool TryDeleteDirectory(string dir)
    {
        try
        {
            Directory.Delete(dir, recursive: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void TryDeleteFile(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // best effort
        }
    }
}
