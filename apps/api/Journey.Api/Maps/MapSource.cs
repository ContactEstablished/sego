using Journey.Api.Hosting;
using Journey.Core.Configuration;
using Journey.Ingest.Maps;

namespace Journey.Api.Maps;

/// <summary>Where offline maps are cut from: the newest public basemap build, or a local file in tests.</summary>
public interface IMapSource
{
    Task<(string Build, string SchemaVersion, IRangeSource Source)> OpenAsync(CancellationToken ct);
}

/// <summary>The public Protomaps builds named in app.config.json (decisions/005).</summary>
public sealed class RemoteMapSource(IHttpClientFactory httpFactory) : IMapSource
{
    public const string ClientName = "maps";

    public async Task<(string Build, string SchemaVersion, IRangeSource Source)> OpenAsync(CancellationToken ct)
    {
        var config = AppConfig.Current;
        if (string.IsNullOrWhiteSpace(config.MapBuildsUrl) || string.IsNullOrWhiteSpace(config.MapBuildBaseUrl))
        {
            throw new InvalidOperationException("This copy of the app has no map source set up.");
        }
        var http = httpFactory.CreateClient(ClientName);
        var build = await MapBuilds.NewestAsync(http, new Uri(config.MapBuildsUrl), config.MapTileSchemaMajor, ct);
        var url = new Uri(new Uri(config.MapBuildBaseUrl), build.Key);
        return (build.Name, build.Version ?? "", new HttpRangeSource(http, url));
    }
}

/// <summary>A local .pmtiles file standing in for the public builds (--dev --map-source, tests).</summary>
public sealed class LocalMapSource(string path) : IMapSource
{
    public Task<(string Build, string SchemaVersion, IRangeSource Source)> OpenAsync(CancellationToken ct)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("The local map file is missing.", path);
        return Task.FromResult(("local", "4.0.0", (IRangeSource)new FileRangeSource(path)));
    }

    public static IMapSource For(IServiceProvider sp)
    {
        var options = sp.GetRequiredService<SidecarOptions>();
        return options.MapSource is { } file
            ? new LocalMapSource(Path.GetFullPath(file))
            : new RemoteMapSource(sp.GetRequiredService<IHttpClientFactory>());
    }
}
