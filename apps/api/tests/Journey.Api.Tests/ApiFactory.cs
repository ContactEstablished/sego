using Journey.Api.Maps;
using Journey.Export;
using Journey.Api.Security;
using Journey.Ingest.Tests;
using Microsoft.AspNetCore.TestHost;
using Journey.Core.Configuration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Journey.Api.Tests;

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public ApiFactory()
    {
        // Keep test runs out of the real app-data folder.
        AppDataDir = Path.Combine(Path.GetTempPath(), "journey-tests", "appdata-" + Guid.NewGuid().ToString("N"));
    }

    public string AppDataDir { get; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var paths = new AppDataPaths(AppDataDir);
        paths.EnsureCreated();
        builder.ConfigureServices(s => s.AddSingleton(paths));
        // Maps are cut from a small synthetic world file: tests never touch the network.
        var world = Path.Combine(AppDataDir, "world");
        Directory.CreateDirectory(world);
        var worldFile = TestMaps.WriteWorld(world, maxZoom: 8);
        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<IMapSource>(new LocalMapSource(worldFile));
            s.AddSingleton<ISiteBundle>(new TestBundle());
        });
    }

    /// <summary>Stands in for the built site files (tests don't run the web build).</summary>
    private sealed class TestBundle : ISiteBundle
    {
        private static readonly Dictionary<string, string> Content = new()
        {
            ["site.js"] = "/* site */",
            ["site.css"] = "/* css */",
            ["map-assets/fonts/Noto Sans Regular/0-255.pbf"] = "glyphs",
        };

        public Stream? Open(string path) => Content.TryGetValue(path, out var s) ? new MemoryStream(System.Text.Encoding.UTF8.GetBytes(s)) : null;

        public IEnumerable<string> Files(string folder) => Content.Keys.Where(k => k.StartsWith(folder + "/", StringComparison.Ordinal));
    }

    public string Token => Services.GetRequiredService<LaunchToken>().Value;

    public HttpClient CreateAuthedClient()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(LaunchToken.HeaderName, Token);
        return client;
    }
}
