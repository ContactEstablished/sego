using Journey.Api.Security;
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
    }

    public string Token => Services.GetRequiredService<LaunchToken>().Value;

    public HttpClient CreateAuthedClient()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(LaunchToken.HeaderName, Token);
        return client;
    }
}
