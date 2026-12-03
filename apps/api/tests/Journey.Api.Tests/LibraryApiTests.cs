using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Journey.Core.Library;

namespace Journey.Api.Tests;

[Collection("api")]
public class LibraryApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static object Journey(string tz = "America/Denver") => new
    {
        templateKey = "mission",
        personTitle = "Title",
        personName = "Test Person",
        journeyName = "Test Journey",
        mainCity = "Test City",
        homeCity = "Home Town",
        startDate = "2026-01-05",
        lengthMonths = 24,
        chapterLengthWeeks = 6,
        timeZoneId = tz,
    };

    [Fact]
    public async Task Create_then_status_reports_the_journey()
    {
        var client = factory.CreateAuthedClient();
        var root = Path.Combine(Path.GetTempPath(), "journey-tests", "lib-" + Guid.NewGuid().ToString("N"));

        var create = await client.PostAsJsonAsync("/api/library/create", new { path = root, journey = Journey() }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, create.StatusCode);
        Assert.True(File.Exists(Path.Combine(root, LibraryLayout.DatabaseFile)));
        Assert.True(Directory.Exists(Path.Combine(root, "derived", "thumb")));

        var status = await client.GetFromJsonAsync<JsonElement>("/api/library", TestContext.Current.CancellationToken);
        Assert.True(status.GetProperty("open").GetBoolean());
        Assert.Equal("Test Person", status.GetProperty("journey").GetProperty("personName").GetString());
        Assert.Equal("2028-01-05", status.GetProperty("journey").GetProperty("plannedEndDate").GetString());

        var settings = await File.ReadAllTextAsync(Path.Combine(factory.AppDataDir, "settings.json"), TestContext.Current.CancellationToken);
        Assert.Contains("lib-", settings, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bad_time_zone_gives_plain_language_problem()
    {
        var client = factory.CreateAuthedClient();
        var root = Path.Combine(Path.GetTempPath(), "journey-tests", "lib-" + Guid.NewGuid().ToString("N"));
        var response = await client.PostAsJsonAsync("/api/library/create", new { path = root, journey = Journey("Not/AZone") }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Contains("time zone", problem.GetProperty("title").GetString(), StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(problem.GetProperty("detail").GetString()));
    }

    [Fact]
    public async Task Opening_a_non_library_folder_explains_what_to_do()
    {
        var client = factory.CreateAuthedClient();
        var response = await client.PostAsJsonAsync("/api/library/open", new { path = Path.GetTempPath() }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Contains("isn't a journey library", problem.GetProperty("title").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Templates_endpoint_serves_mission()
    {
        var client = factory.CreateAuthedClient();
        var t = await client.GetFromJsonAsync<JsonElement>("/api/templates/mission", TestContext.Current.CancellationToken);
        Assert.Equal("transfer", t.GetProperty("terms").GetProperty("chapter").GetString());
    }

    [Fact]
    public async Task Shutdown_is_accepted()
    {
        // Uses its own factory: stopping the host would break the shared fixture.
        await using var own = new ApiFactory();
        var client = own.CreateAuthedClient();
        var response = await client.PostAsync(new Uri("/api/system/shutdown", UriKind.Relative), null, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }
}
