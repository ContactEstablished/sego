using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Journey.Api.Tests;

[Collection("api")]
public class ImportApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private static string TempPath(string prefix) => Path.Combine(Path.GetTempPath(), "journey-tests", prefix + Guid.NewGuid().ToString("N"));

    private async Task<(HttpClient Client, string Root)> NewLibraryAsync()
    {
        var client = factory.CreateAuthedClient();
        var root = TempPath("lib-");
        var create = await client.PostAsJsonAsync("/api/library/create", new
        {
            path = root,
            journey = new
            {
                templateKey = "mission",
                personName = "Test Person",
                journeyName = "Test Journey",
                startDate = "2025-09-01",
                lengthMonths = 24,
                chapterLengthWeeks = 6,
                timeZoneId = "America/Mexico_City",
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
            if (done(value))
            {
                return value;
            }

            if (DateTime.UtcNow > deadline)
            {
                Assert.Fail($"Timed out waiting on {url}: {value}");
            }

            await Task.Delay(200, Ct);
        }
    }

    private static Task<JsonElement> WaitForJobsAsync(HttpClient client, int count) =>
        WaitForAsync(client, "/api/jobs", jobs =>
            jobs.GetArrayLength() >= count &&
            jobs.EnumerateArray().All(j => j.GetProperty("status").GetString() is "Succeeded" or "Failed" or "Cancelled"));

    [Fact]
    public async Task A_photo_dropped_in_the_inbox_folder_is_imported_and_moved_aside()
    {
        var (client, root) = await NewLibraryAsync();
        File.Copy(Fixture("sample-gps.jpg"), Path.Combine(root, "inbox", "sample-gps.jpg"));

        var media = await WaitForAsync(client, "/api/media", m => m.GetArrayLength() == 1);
        var item = media[0];
        Assert.Equal("sample-gps.jpg", item.GetProperty("originalFileName").GetString());
        Assert.Equal("Inbox", item.GetProperty("source").GetString());
        // 2025-11-01 22:41 UTC is 16:41 in Mexico City, in week 9 of a journey starting 2025-09-01.
        Assert.Equal("2025-11-01T16:41", item.GetProperty("takenAtLocal").GetString());
        Assert.Equal(9, item.GetProperty("week").GetInt32());

        await WaitForAsync(client, "/api/jobs", j => j[0].GetProperty("status").GetString() == "Succeeded");
        Assert.False(File.Exists(Path.Combine(root, "inbox", "sample-gps.jpg")));
        Assert.True(File.Exists(Path.Combine(root, "inbox", ".imported", "sample-gps.jpg")));

        var thumb = await client.GetAsync($"/api/media/{item.GetProperty("id").GetString()}/thumb", Ct);
        Assert.Equal(HttpStatusCode.OK, thumb.StatusCode);
        Assert.Equal("image/jpeg", thumb.Content.Headers.ContentType?.MediaType);
        Assert.Contains("immutable", thumb.Headers.CacheControl?.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dropped_paths_are_copied_deduped_and_problems_are_explained()
    {
        var (client, _) = await NewLibraryAsync();
        var folder = TempPath("drop-");
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        File.Copy(Fixture("sample-gps.jpg"), Path.Combine(folder, "a.jpg"));
        File.Copy(Fixture("sample-gps.heic"), Path.Combine(folder, "sub", "b.heic"));
        await File.WriteAllTextAsync(Path.Combine(folder, "notes.txt"), "not a photo", Ct);

        var start = await client.PostAsJsonAsync("/api/import/paths", new { paths = new[] { folder } }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);

        var jobs = await WaitForJobsAsync(client, 1);
        var job = jobs[0];
        Assert.Equal(3, job.GetProperty("total").GetInt32());
        Assert.Equal(2, job.GetProperty("imported").GetInt32());
        Assert.Equal(1, job.GetProperty("problems").GetInt32());
        Assert.Equal("notes.txt", job.GetProperty("problemFiles")[0].GetProperty("file").GetString());
        Assert.Contains("2 new items added", job.GetProperty("summary").GetString(), StringComparison.Ordinal);

        // Copied, not moved.
        Assert.True(File.Exists(Path.Combine(folder, "a.jpg")));
        Assert.True(File.Exists(Path.Combine(folder, "sub", "b.heic")));

        var again = await client.PostAsJsonAsync("/api/import/paths", new { paths = new[] { Path.Combine(folder, "a.jpg") } }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, again.StatusCode);
        jobs = await WaitForJobsAsync(client, 2);
        Assert.Equal(1, jobs[0].GetProperty("duplicates").GetInt32());

        var media = await client.GetFromJsonAsync<JsonElement>("/api/media", Ct);
        Assert.Equal(2, media.GetArrayLength());
    }

    [Fact]
    public async Task Missing_paths_get_a_plain_language_problem()
    {
        var (client, _) = await NewLibraryAsync();
        var response = await client.PostAsJsonAsync("/api/import/paths", new { paths = new[] { TempPath("nowhere-") } }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Contains("couldn't be found", problem.GetProperty("title").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Uploads_land_in_the_inbox_and_get_imported()
    {
        var (client, root) = await NewLibraryAsync();
        using var form = new MultipartFormDataContent();
        var bytes = await File.ReadAllBytesAsync(Fixture("sample-nometa.jpg"), Ct);
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(file, "files", "upload.jpg");
        form.Add(new ByteArrayContent([1, 2, 3]), "files", "virus.exe");

        var response = await client.PostAsync("/api/import/upload", form, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(1, result.GetProperty("saved").GetInt32());
        Assert.Equal("virus.exe", result.GetProperty("skipped")[0].GetString());

        var media = await WaitForAsync(client, "/api/media", m => m.GetArrayLength() == 1);
        Assert.Equal("upload.jpg", media[0].GetProperty("originalFileName").GetString());
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "inbox"), "*.uploading"));
    }

    [Fact]
    public async Task Media_can_be_starred_captioned_restricted_and_hidden_in_bulk()
    {
        var (client, _) = await NewLibraryAsync();
        var folder = TempPath("drop-");
        Directory.CreateDirectory(folder);
        File.Copy(Fixture("sample-gps.jpg"), Path.Combine(folder, "a.jpg"));
        File.Copy(Fixture("sample-nometa.jpg"), Path.Combine(folder, "b.jpg"));
        (await client.PostAsJsonAsync("/api/import/paths", new { paths = new[] { folder } }, Ct)).EnsureSuccessStatusCode();
        var media = await WaitForAsync(client, "/api/media", m => m.GetArrayLength() == 2);
        var ids = media.EnumerateArray().Select(m => m.GetProperty("id").GetString()).ToArray();

        var star = await client.PatchAsJsonAsync("/api/media", new { ids, starred = true, visibility = "Public" }, Ct);
        Assert.Equal(HttpStatusCode.OK, star.StatusCode);
        var caption = await client.PatchAsJsonAsync("/api/media", new { ids = new[] { ids[0] }, caption = "  First day  " }, Ct);
        caption.EnsureSuccessStatusCode();
        var hide = await client.PatchAsJsonAsync("/api/media", new { ids = new[] { ids[1] }, hidden = true }, Ct);
        hide.EnsureSuccessStatusCode();

        var visible = await client.GetFromJsonAsync<JsonElement>("/api/media", Ct);
        Assert.Equal(1, visible.GetArrayLength());
        Assert.Equal("First day", visible[0].GetProperty("caption").GetString());
        Assert.True(visible[0].GetProperty("starred").GetBoolean());
        Assert.Equal("Public", visible[0].GetProperty("visibility").GetString());

        var all = await client.GetFromJsonAsync<JsonElement>("/api/media?includeHidden=true", Ct);
        Assert.Equal(2, all.GetArrayLength());

        var empty = await client.PatchAsJsonAsync("/api/media", new { ids = Array.Empty<string>(), starred = true }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
    }

    [Fact]
    public async Task Progress_stream_sends_job_events()
    {
        var (client, root) = await NewLibraryAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/jobs/stream");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);

        await using var stream = await response.Content.ReadAsStreamAsync(Ct);
        using var reader = new StreamReader(stream);
        Assert.Equal(": connected", await reader.ReadLineAsync(Ct));

        File.Copy(Fixture("sample-nometa.jpg"), Path.Combine(root, "inbox", "x.jpg"));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        string? line;
        do
        {
            line = await reader.ReadLineAsync(timeout.Token);
        }
        while (line is not null && line != "event: job");

        Assert.Equal("event: job", line);
        var data = await reader.ReadLineAsync(timeout.Token);
        Assert.StartsWith("data: {", data, StringComparison.Ordinal);
    }
}
