using System.Diagnostics;
using System.Text.Json;
using Journey.Ingest.Images;
using Journey.Ingest.Metadata;

namespace Journey.Api.Hosting;

/// <summary>
/// <c>journey-api --self-test &lt;image&gt; &lt;outDir&gt;</c>: decodes an image (e.g. HEIC), writes a JPEG
/// thumbnail and reports metadata as JSON, and checks the files exported sites are made from are embedded. Used by CI against the published single-file sidecar
/// (docs/decisions/002) and handy for support diagnostics. Exit code 0 = success.
/// </summary>
public static class SelfTest
{
    public static int Run(IReadOnlyList<string> args)
    {
        if (args.Count < 3)
        {
            Console.Error.WriteLine("Usage: journey-api --self-test <image> <outDir>");
            return 2;
        }

        var input = args[1];
        var outDir = args[2];
        try
        {
            var sw = Stopwatch.StartNew();
            var meta = MediaMetadataReader.Read(input);
            var thumbPath = Path.Combine(outDir, Path.GetFileNameWithoutExtension(input) + ".thumb.jpg");
            var (w, h) = DerivedImageWriter.WriteJpeg(input, thumbPath, DerivedImageWriter.ThumbEdge);
            var thumbMeta = MediaMetadataReader.Read(thumbPath);
            sw.Stop();

            var report = new
            {
                ok = true,
                os = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
                arch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(),
                magick = ImageMagick.MagickNET.Version,
                heicReadable = DerivedImageWriter.CanReadHeic(),
                input,
                takenAtLocal = meta.TakenAtLocal,
                takenAtUtc = meta.TakenAtUtc,
                offsetMinutes = meta.TakenOffsetMinutes,
                latitude = meta.Latitude,
                longitude = meta.Longitude,
                thumbnail = thumbPath,
                thumbWidth = w,
                thumbHeight = h,
                thumbHasGps = thumbMeta.Latitude is not null,
                // The exported site is made from these embedded files (decisions/006).
                siteBundle = SiteFilesEmbedded(),
                elapsedMs = sw.ElapsedMilliseconds,
            };
            Console.Out.WriteLine(JsonSerializer.Serialize(report));
            return report.heicReadable && !report.thumbHasGps && report.siteBundle ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Out.WriteLine(JsonSerializer.Serialize(new { ok = false, error = ex.GetType().Name, message = ex.Message }));
            return 1;
        }
    }

    private static bool SiteFilesEmbedded()
    {
        var ui = new Microsoft.Extensions.FileProviders.ManifestEmbeddedFileProvider(typeof(SelfTest).Assembly, "wwwroot");
        return ui.GetFileInfo("export/site.js").Exists && ui.GetFileInfo("export/site.css").Exists;
    }
}
