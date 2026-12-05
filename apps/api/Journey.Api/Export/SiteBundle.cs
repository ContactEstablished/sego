using Journey.Export;
using Microsoft.Extensions.FileProviders;

namespace Journey.Api.Export;

/// <summary>
/// The exported site's files. In the app they're embedded: <c>wwwroot/export/site.js|site.css</c> (the
/// classic-script build, vite.export.config.ts) and <c>wwwroot/map-assets/</c> (map label fonts). In
/// development (<c>--web-dir apps/web</c>) they're read from <c>dist-export/</c> and <c>public/</c>.
/// </summary>
public sealed class SiteBundle(IFileProvider siteFiles, string sitePrefix, IFileProvider assets, string assetsPrefix) : ISiteBundle
{
    public static SiteBundle Embedded(IFileProvider ui) => new(ui, "export/", ui, "");

    public static SiteBundle FromWebDir(string webDir) =>
        new(new PhysicalFileProvider(Path.GetFullPath(Path.Combine(webDir, "dist-export"))), "",
            new PhysicalFileProvider(Path.GetFullPath(Path.Combine(webDir, "public"))), "");

    public Stream? Open(string path)
    {
        var file = path.StartsWith("map-assets/", StringComparison.Ordinal)
            ? assets.GetFileInfo(assetsPrefix + path)
            : siteFiles.GetFileInfo(sitePrefix + path);
        return file.Exists && !file.IsDirectory ? file.CreateReadStream() : null;
    }

    public IEnumerable<string> Files(string folder)
    {
        var (provider, prefix) = folder.StartsWith("map-assets", StringComparison.Ordinal) ? (assets, assetsPrefix) : (siteFiles, sitePrefix);
        var pending = new Stack<string>();
        pending.Push(folder);
        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            foreach (var entry in provider.GetDirectoryContents(prefix + dir))
            {
                var path = $"{dir}/{entry.Name}";
                if (entry.IsDirectory)
                {
                    pending.Push(path);
                }
                else
                {
                    yield return path;
                }
            }
        }
    }
}
