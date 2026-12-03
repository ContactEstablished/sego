using System.Net;
using System.Net.Http.Json;
using Journey.Api.Hosting;
using Journey.Api.Security;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Journey.Api.Tests;

[Collection("api")]
public class SecurityTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Api_requires_token()
    {
        var client = factory.CreateClient();
        var response = await client.GetAsync(new Uri("/api/system/health", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Health_ok_with_token_header()
    {
        var client = factory.CreateAuthedClient();
        var health = await client.GetFromJsonAsync<HealthDto>("/api/system/health", TestContext.Current.CancellationToken);
        Assert.Equal("ok", health!.Status);
    }

    [Fact]
    public async Task Query_token_is_swapped_for_strict_httponly_cookie()
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var response = await client.GetAsync(new Uri($"/studio.html?x=1&t={factory.Token}", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/studio.html?x=1", response.Headers.Location!.OriginalString);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith($"{LaunchToken.CookieName}={factory.Token}", cookie, StringComparison.Ordinal);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Cookie_authorizes_api_calls()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Cookie", $"{LaunchToken.CookieName}={factory.Token}");
        var response = await client.GetAsync(new Uri("/api/system/health", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Wrong_token_is_rejected()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(LaunchToken.HeaderName, "nope");
        var response = await client.GetAsync(new Uri("/api/system/health", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("evil.example.com")]
    [InlineData("127.0.0.1.evil.example.com")]
    public async Task Foreign_host_header_is_rejected(string host)
    {
        var client = factory.CreateAuthedClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/system/health");
        request.Headers.Host = host;
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public void Sidecar_options_parse()
    {
        var o = SidecarOptions.Parse(["--port", "0", "--parent-pid", "1234", "--app-data", "/x", "--dev"]);
        Assert.Equal(0, o.Port);
        Assert.Equal(1234, o.ParentPid);
        Assert.Equal("/x", o.AppDataDir);
        Assert.True(o.Dev);
        Assert.Throws<ArgumentException>(() => SidecarOptions.Parse(["--port", "70000"]));
    }

    [Fact]
    public void Watchdog_detects_missing_process() =>
        Assert.Null(ParentProcessWatchdog.TryGetStartTime(int.MaxValue));

    private sealed record HealthDto(string Status, string App, string Version, bool LibraryOpen);
}
