using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Journey.Api.Tests;

[Collection("api")]
public class MapApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Square = """{"type":"Polygon","coordinates":[[[10,10],[10.02,10],[10.02,10.02],[10,10.02],[10,10]]]}""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private async Task<(HttpClient Client, string Root)> NewLibraryAsync()
    {
        var client = factory.CreateAuthedClient();
        var root = Path.Combine(Path.GetTempPath(), "journey-tests", "lib-" + Guid.NewGuid().ToString("N"));
        var create = await client.PostAsJsonAsync("/api/library/create", new
        {
            path = root,
            journey = new
            {
                templateKey = "mission", personName = "Test Person", journeyName = "Test Journey",
                startDate = "2026-01-05", lengthMonths = 24, chapterLengthWeeks = 6, timeZoneId = "America/Denver",
            },
        }, Ct);
        create.EnsureSuccessStatusCode();
        return (client, root);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task<JsonElement> WaitForAsync(HttpClient client, string url, Func<JsonElement, bool> done)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            var value = await client.GetFromJsonAsync<JsonElement>(url, Ct);
            if (done(value)) return value;
            if (DateTime.UtcNow > deadline) Assert.Fail($"Timed out waiting on {url}: {value}");
            await Task.Delay(200, Ct);
        }
    }

    [Fact]
    public async Task Places_search_works_offline()
    {
        var client = factory.CreateAuthedClient();
        var hits = await client.GetFromJsonAsync<JsonElement>("/api/places?q=tokyo", Ct);
        Assert.Equal("JP", hits[0].GetProperty("countryCode").GetString());
        Assert.Contains("Japan", hits[0].GetProperty("label").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Photos_without_gps_land_in_the_area_served_that_day_and_can_be_placed_by_hand()
    {
        var (client, root) = await NewLibraryAsync();

        // A photo with no metadata, taken (by file time) during transfer 1, and one with GPS.
        var noGps = Path.Combine(root, "inbox", "street.jpg");
        File.Copy(Fixture("sample-nometa.jpg"), noGps);
        File.SetLastWriteTimeUtc(noGps, new DateTime(2026, 1, 20, 18, 0, 0, DateTimeKind.Utc));
        File.Copy(Fixture("sample-gps.jpg"), Path.Combine(root, "inbox", "gps.jpg"));
        await WaitForAsync(client, "/api/jobs", j => j.GetArrayLength() > 0 && j[0].GetProperty("status").GetString() == "Succeeded" && j[0].GetProperty("done").GetInt32() == 2);

        var coverage = await client.GetFromJsonAsync<JsonElement>("/api/media/coverage", Ct);
        Assert.Equal((1, 1), (coverage.GetProperty("exact").GetInt32(), coverage.GetProperty("needsReview").GetInt32()));

        // Draw an area and give it to transfer 1: the photo is placed there.
        var bad = await client.PostAsJsonAsync("/api/areas", new { name = "Nowhere", polygonGeoJson = "{}" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var area = await JsonAsync(await client.PostAsJsonAsync("/api/areas", new { name = "North side", color = "#2F5D6B", polygonGeoJson = Square }, Ct));
        var areaId = area.GetProperty("id").GetGuid();
        Assert.Equal(10.01, area.GetProperty("lat").GetDouble(), 6);

        var input = new
        {
            kind = "Transfer", number = 1, name = "Transfer 1", startDate = "2026-01-05", endDate = "2026-02-15",
            notes = (string?)null, people = Array.Empty<object>(), areaId,
        };
        var t1 = await JsonAsync(await client.PostAsJsonAsync("/api/chapters", input, Ct));
        Assert.Equal(areaId, t1.GetProperty("areaId").GetGuid());

        var media = await client.GetFromJsonAsync<JsonElement>("/api/media", Ct);
        var placed = media.EnumerateArray().Single(m => m.GetProperty("locationSource").GetString() != "Exif");
        Assert.Equal("AreaByDate", placed.GetProperty("locationSource").GetString());
        Assert.Equal(10.01, placed.GetProperty("lat").GetDouble(), 6);
        coverage = await client.GetFromJsonAsync<JsonElement>("/api/media/coverage", Ct);
        Assert.Equal((1, 1, 0), (coverage.GetProperty("exact").GetInt32(), coverage.GetProperty("byArea").GetInt32(), coverage.GetProperty("needsReview").GetInt32()));

        // The site map counts it on the area and names the area; the GPS photo is a coarsened cluster.
        var map = await client.GetFromJsonAsync<JsonElement>("/api/site/map?edition=Family", Ct);
        Assert.Equal(1, map.GetProperty("areas")[0].GetProperty("counts")[0].GetProperty("photos").GetInt32());

        // Taking the area away from the transfer un-places it; placing it by hand sticks.
        var withoutArea = new { input.kind, input.number, input.name, input.startDate, input.endDate, input.notes, input.people, areaId = (Guid?)null };
        await JsonAsync(await client.PutAsJsonAsync($"/api/chapters/{t1.GetProperty("id").GetGuid()}", withoutArea, Ct));
        coverage = await client.GetFromJsonAsync<JsonElement>("/api/media/coverage", Ct);
        Assert.Equal(1, coverage.GetProperty("needsReview").GetInt32());

        var id = placed.GetProperty("id").GetGuid();
        coverage = await JsonAsync(await client.PostAsJsonAsync("/api/media/place", new { ids = new[] { id }, areaId }, Ct));
        Assert.Equal(1, coverage.GetProperty("manual").GetInt32());

        // Deleting the area sends hand-placed photos back to "needs review".
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/areas/{areaId}", Ct)).StatusCode);
        coverage = await client.GetFromJsonAsync<JsonElement>("/api/media/coverage", Ct);
        Assert.Equal((0, 1), (coverage.GetProperty("manual").GetInt32(), coverage.GetProperty("needsReview").GetInt32()));
    }

    [Fact]
    public async Task Downloads_a_city_map_and_serves_it_in_ranges()
    {
        var (client, root) = await NewLibraryAsync();
        var city = new { centerLat = 19.04, centerLon = -98.21, widthKm = 30 };

        var plan = await JsonAsync(await client.PostAsJsonAsync("/api/maps/plan", new { kind = "City", city }, Ct));
        Assert.True(plan.GetProperty("fits").GetBoolean());
        Assert.True(plan.GetProperty("sizeBytes").GetInt64() > 0);
        Assert.Equal("local", plan.GetProperty("build").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync("/api/journey/places", new
        {
            main = new { name = "Big City", lat = 19.04, lon = -98.21 },
            home = new { name = "Hometown", lat = 33.42, lon = -111.82 },
        }, Ct)).StatusCode);
        await JsonAsync(await client.PostAsJsonAsync("/api/maps/download", new { city, overview = true }, Ct));
        var status = await WaitForAsync(client, "/api/maps", s => s.GetProperty("job").GetProperty("status").GetString() is "Succeeded" or "Failed");
        Assert.Equal("Succeeded", status.GetProperty("job").GetProperty("status").GetString());
        var files = status.GetProperty("files");
        Assert.Equal(["City", "Overview"], files.EnumerateArray().Select(f => f.GetProperty("kind").GetString()));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(root, "maps"), "*.pmtiles").Length);
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "maps"), "*.tmp"));

        // The overview box covers home and the city.
        var overview = files[1];
        Assert.True(overview.GetProperty("minLon").GetDouble() < -111.82 && overview.GetProperty("maxLon").GetDouble() > -98.21);

        using var request = new HttpRequestMessage(HttpMethod.Get, files[0].GetProperty("url").GetString());
        request.Headers.Range = new RangeHeaderValue(0, 6);
        var part = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
        Assert.Equal("PMTiles", await part.Content.ReadAsStringAsync(Ct));

        // Downloading again replaces the old file rather than piling them up.
        await JsonAsync(await client.PostAsJsonAsync("/api/maps/download", new { city = new { centerLat = 19.04, centerLon = -98.21, widthKm = 10 }, overview = false }, Ct));
        await Task.Delay(100, Ct);
        status = await WaitForAsync(client, "/api/maps", s => s.GetProperty("job").GetProperty("status").GetString() is "Succeeded" or "Failed");
        Assert.Equal(2, status.GetProperty("files").GetArrayLength());

        var map = await client.GetFromJsonAsync<JsonElement>("/api/site/map", Ct);
        Assert.Equal("City", map.GetProperty("city").GetProperty("kind").GetString());
        Assert.Equal(["home", "city", "return"], map.GetProperty("route").EnumerateArray().Select(r => r.GetProperty("kind").GetString()));
    }

    [Fact]
    public async Task A_place_off_the_map_is_refused_in_plain_words()
    {
        var (client, _) = await NewLibraryAsync();
        var bad = await client.PostAsJsonAsync("/api/maps/plan", new { kind = "City", city = new { centerLat = 200.0, centerLon = 0.0, widthKm = 30 } }, Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        var problem = await bad.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Contains("place", problem.GetProperty("title").GetString(), StringComparison.Ordinal);
    }
}
