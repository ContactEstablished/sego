using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Journey.Api.Tests;

[Collection("api")]
public class ExportApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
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
    public async Task Builds_the_site_in_the_journeys_look_and_lists_the_build()
    {
        var (client, root) = await NewLibraryAsync();
        File.Copy(Fixture("sample-gps.jpg"), Path.Combine(root, "inbox", "gps.jpg"));
        await WaitForAsync(client, "/api/jobs", j => j.GetArrayLength() > 0 && j[0].GetProperty("status").GetString() == "Succeeded");

        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync("/api/journey/theme", new { theme = "starlight" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/journey/theme", new { theme = "neon" }, Ct)).StatusCode);

        var status = await client.GetFromJsonAsync<JsonElement>("/api/export", Ct);
        Assert.Equal("starlight", status.GetProperty("theme").GetString());
        Assert.NotEqual("Running", status.GetProperty("job").GetProperty("status").GetString()); // one host serves both tests in this class

        var start = await client.PostAsJsonAsync("/api/export/start", new { edition = "Family", target = "Folder" }, Ct);
        Assert.True(start.IsSuccessStatusCode, await start.Content.ReadAsStringAsync(Ct));
        var done = await WaitForAsync(client, "/api/export", s => s.GetProperty("job").GetProperty("status").GetString() is not "Running");
        var job = done.GetProperty("job");
        Assert.True(job.GetProperty("status").GetString() == "Succeeded", job.ToString());
        var name = job.GetProperty("result").GetProperty("name").GetString()!;
        Assert.StartsWith("family-", name);

        var build = Assert.Single(done.GetProperty("builds").EnumerateArray());
        Assert.Equal(name, build.GetProperty("name").GetString());
        Assert.Equal("Folder", build.GetProperty("target").GetString());

        var folder = Path.Combine(root, "exports", name);
        Assert.Contains("data-theme=\"starlight\"", await File.ReadAllTextAsync(Path.Combine(folder, "index.html"), Ct));
        Assert.Contains("\"theme\":\"starlight\"", await File.ReadAllTextAsync(Path.Combine(folder, "data", "journey.js"), Ct));

        // Only builds in the exports folder can be opened.
        var open = await client.PostAsJsonAsync("/api/export/open", new { name = "../../somewhere", site = false }, Ct);
        Assert.Equal(HttpStatusCode.NotFound, open.StatusCode);
    }

    [Fact]
    public async Task Map_pictures_must_be_jpegs_of_a_map_in_the_library()
    {
        var (client, _) = await NewLibraryAsync();
        const string query = "kind=City&theme=keepsake&west=-9.2&south=38.7&east=-9.1&north=38.8&width=1600&height=1200";

        // No such map file.
        using var jpeg = new ByteArrayContent(await File.ReadAllBytesAsync(Fixture("sample-nometa.jpg"), Ct));
        jpeg.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        var unknown = await client.PutAsync($"/api/export/map-picture?mapFileId={Guid.NewGuid()}&{query}", jpeg, Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknown.StatusCode);

        // Download a (synthetic) map, then send a picture of it, and something that isn't a JPEG.
        var download = await client.PostAsJsonAsync("/api/maps/download", new { city = new { centerLat = 10.01, centerLon = 10.01, widthKm = 10 }, overview = false }, Ct);
        download.EnsureSuccessStatusCode();
        var maps = await WaitForAsync(client, "/api/maps", m => m.GetProperty("job").GetProperty("status").GetString() is not "Running");
        var mapId = maps.GetProperty("files")[0].GetProperty("id").GetString();

        using var good = new ByteArrayContent(await File.ReadAllBytesAsync(Fixture("sample-nometa.jpg"), Ct));
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsync($"/api/export/map-picture?mapFileId={mapId}&{query}", good, Ct)).StatusCode);
        using var bad = new ByteArrayContent("<svg/>"u8.ToArray());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PutAsync($"/api/export/map-picture?mapFileId={mapId}&{query}", bad, Ct)).StatusCode);

        var status = await client.GetFromJsonAsync<JsonElement>("/api/export", Ct);
        var picture = Assert.Single(status.GetProperty("mapPictures").EnumerateArray());
        Assert.Equal(mapId, picture.GetProperty("mapFileId").GetString());

        // A website build carries the zoomable map; both carry the picture.
        (await client.PostAsJsonAsync("/api/export/start", new { edition = "Public", target = "Website" }, Ct)).EnsureSuccessStatusCode();
        var done = await WaitForAsync(client, "/api/export", s => s.GetProperty("job").GetProperty("status").GetString() is not "Running");
        var result = done.GetProperty("job").GetProperty("result");
        Assert.True(result.GetProperty("zoomableMap").GetBoolean(), done.ToString());
        Assert.True(result.GetProperty("mapPictures").GetBoolean());
    }
}
