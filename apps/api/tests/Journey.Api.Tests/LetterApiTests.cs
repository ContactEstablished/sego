using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Journey.Ingest.Tests;

namespace Journey.Api.Tests;

[Collection("api")]
public class LetterApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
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
                startDate = "2026-01-05",
                lengthMonths = 24,
                chapterLengthWeeks = 6,
                timeZoneId = "America/Denver",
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

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    [Fact]
    public async Task An_email_dropped_in_the_inbox_becomes_a_letter()
    {
        var (client, root) = await NewLibraryAsync();
        var staging = TempPath("eml-");
        Directory.CreateDirectory(staging);
        var eml = Path.Combine(staging, "week 11.eml");
        TestEmails.WriteLetter(eml, Fixture("sample-gps.jpg"), Fixture("sample-nometa.jpg"));
        File.Copy(eml, Path.Combine(root, "inbox", "week 11.eml"));

        var jobs = await WaitForAsync(client, "/api/jobs", j => j.GetArrayLength() == 1 && j[0].GetProperty("status").GetString() == "Succeeded");
        Assert.Equal("1 letter added.", jobs[0].GetProperty("summary").GetString());
        var letterId = jobs[0].GetProperty("letterIds")[0].GetString();
        Assert.True(File.Exists(Path.Combine(root, "inbox", ".imported", "week 11.eml")));

        var letters = await client.GetFromJsonAsync<JsonElement>("/api/letters", Ct);
        var summary = Assert.Single(letters.EnumerateArray());
        Assert.Equal(letterId, summary.GetProperty("id").GetString());
        Assert.Equal(11, summary.GetProperty("weekNumber").GetInt32());
        Assert.Equal("2026-03-16", summary.GetProperty("pDayDate").GetString());
        Assert.True(summary.GetProperty("fromEmail").GetBoolean());

        var letter = await client.GetFromJsonAsync<JsonElement>($"/api/letters/{letterId}", Ct);
        Assert.Equal("Rain and tamales", letter.GetProperty("title").GetString());
        var media = letter.GetProperty("media");
        Assert.Equal(2, media.GetArrayLength());
        Assert.Equal("Inline", media[0].GetProperty("role").GetString());
        Assert.Equal("Letter", media[0].GetProperty("media").GetProperty("source").GetString());
        Assert.Contains($"(media:{media[0].GetProperty("mediaId").GetString()})", letter.GetProperty("bodyMarkdown").GetString());
        Assert.True(File.Exists(Path.Combine(root, "letters", "2026", "week 11.eml")));

        // The photos got thumbnails like any other import.
        var thumb = await client.GetAsync($"/api/media/{media[1].GetProperty("mediaId").GetString()}/thumb", Ct);
        Assert.Equal(HttpStatusCode.OK, thumb.StatusCode);
    }

    [Fact]
    public async Task A_pasted_letter_gets_its_week_and_can_be_edited_with_photos()
    {
        var (client, _) = await NewLibraryAsync();
        var week = await client.GetFromJsonAsync<JsonElement>("/api/letters/week?date=2026-03-23", Ct);
        Assert.Equal(12, week.GetProperty("weekNumber").GetInt32());

        var created = await JsonAsync(await client.PostAsJsonAsync("/api/letters",
            new { pDayDate = "2026-03-23", title = " ", bodyMarkdown = "Hola!\r\n\r\nShort week." }, Ct));
        Assert.Equal("Week 12", created.GetProperty("title").GetString());
        Assert.Equal("Hola!\n\nShort week.", created.GetProperty("bodyMarkdown").GetString());
        Assert.Equal("Family", created.GetProperty("visibility").GetString());
        var id = created.GetProperty("id").GetString();

        var photo = await ImportPhotoAsync(client, "sample-gps.jpg");
        var edited = await JsonAsync(await client.PutAsJsonAsync($"/api/letters/{id}", new
        {
            title = "Short week",
            pDayDate = "2026-03-23",
            bodyMarkdown = $"Hola!\n\n![The street](media:{photo})\n\nShort week.",
            visibility = "Public",
            media = new[] { photo },
        }, Ct));
        Assert.Equal("Short week", edited.GetProperty("title").GetString());
        Assert.Equal("Inline", edited.GetProperty("media")[0].GetProperty("role").GetString());

        // "Add to letter" from the Inbox skips what's already there.
        var other = await ImportPhotoAsync(client, "sample-nometa.jpg");
        var added = await JsonAsync(await client.PostAsJsonAsync($"/api/letters/{id}/media", new { ids = new[] { photo, other } }, Ct));
        Assert.Equal(2, added.GetProperty("media").GetArrayLength());
        Assert.Equal("Gallery", added.GetProperty("media")[1].GetProperty("role").GetString());

        var noDate = await client.PostAsJsonAsync("/api/letters", new { bodyMarkdown = "x" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, noDate.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/letters/{id}", Ct)).StatusCode);
        Assert.Equal(2, (await client.GetFromJsonAsync<JsonElement>("/api/media", Ct)).GetArrayLength()); // photos stay
    }

    [Fact]
    public async Task A_baptism_makes_its_public_photos_family_only_and_the_site_respects_editions()
    {
        var (client, _) = await NewLibraryAsync();
        var photo = await ImportPhotoAsync(client, "sample-gps.jpg");
        (await client.PatchAsJsonAsync("/api/media", new { ids = new[] { photo }, visibility = "Public" }, Ct)).EnsureSuccessStatusCode();

        var letter = await JsonAsync(await client.PostAsJsonAsync("/api/letters",
            new { pDayDate = "2026-03-16", title = "A big week", bodyMarkdown = "Hola!", visibility = "Public" }, Ct));
        var letterId = letter.GetProperty("id").GetString();

        var saved = await JsonAsync(await client.PostAsJsonAsync("/api/hallmarks", new
        {
            type = "baptism", date = "2026-03-14", title = "A baptism", letterId, media = new[] { photo },
        }, Ct));
        var hallmark = saved.GetProperty("hallmark");
        Assert.True(hallmark.GetProperty("starred").GetBoolean());
        Assert.Equal("Family", hallmark.GetProperty("visibility").GetString());
        Assert.Equal("Baptism", hallmark.GetProperty("label").GetString());
        Assert.Equal(1, saved.GetProperty("mediaMadePrivate").GetInt32());
        Assert.Equal("Family", saved.GetProperty("madePrivateAs").GetString());
        Assert.Equal("Family", (await client.GetFromJsonAsync<JsonElement>("/api/media", Ct))[0].GetProperty("visibility").GetString());

        // The author may raise it again on purpose; editing the hallmark later doesn't overrule them.
        (await client.PatchAsJsonAsync("/api/media", new { ids = new[] { photo }, visibility = "Public" }, Ct)).EnsureSuccessStatusCode();
        var hid = hallmark.GetProperty("id").GetString();
        var again = await JsonAsync(await client.PutAsJsonAsync($"/api/hallmarks/{hid}", new
        {
            type = "baptism", date = "2026-03-14", title = "A baptism (renamed)", starred = true, visibility = "Family", letterId, media = new[] { photo },
        }, Ct));
        Assert.Equal(0, again.GetProperty("mediaMadePrivate").GetInt32());
        Assert.Equal("Public", (await client.GetFromJsonAsync<JsonElement>("/api/media", Ct))[0].GetProperty("visibility").GetString());

        // Back to Family for the edition checks below.
        (await client.PatchAsJsonAsync("/api/media", new { ids = new[] { photo }, visibility = "Family" }, Ct)).EnsureSuccessStatusCode();

        var family = await client.GetFromJsonAsync<JsonElement>("/api/site/timeline?edition=family", Ct);
        Assert.Equal("Family", family.GetProperty("journey").GetProperty("edition").GetString());
        Assert.Single(family.GetProperty("hallmarks").EnumerateArray());
        Assert.Equal("11", family.GetProperty("hallmarks")[0].GetProperty("letterKey").GetString());

        var pub = await client.GetFromJsonAsync<JsonElement>("/api/site/timeline?edition=public", Ct);
        Assert.Empty(pub.GetProperty("hallmarks").EnumerateArray());
        Assert.Single(pub.GetProperty("letters").EnumerateArray());

        var page = await client.GetFromJsonAsync<JsonElement>("/api/site/letters/11?edition=family", Ct);
        Assert.Single(page.GetProperty("hallmarks").EnumerateArray());
        var publicPage = await client.GetFromJsonAsync<JsonElement>("/api/site/letters/11?edition=public", Ct);
        Assert.Empty(publicPage.GetProperty("hallmarks").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/site/letters/99", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/site/timeline?edition=secret", Ct)).StatusCode);
    }

    [Fact]
    public async Task Hallmarks_need_a_known_type_and_custom_ones_need_a_name()
    {
        var (client, _) = await NewLibraryAsync();

        var unknown = await client.PostAsJsonAsync("/api/hallmarks", new { type = "wedding", date = "2026-03-14" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        var computed = await client.PostAsJsonAsync("/api/hallmarks", new { type = "halfway", date = "2026-03-14" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, computed.StatusCode);
        var nameless = await client.PostAsJsonAsync("/api/hallmarks", new { type = "custom", date = "2026-03-14" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, nameless.StatusCode);
        Assert.Contains("needs a name", await nameless.Content.ReadAsStringAsync(Ct));

        var custom = await JsonAsync(await client.PostAsJsonAsync("/api/hallmarks", new { type = "custom", customLabel = "First snow", date = "2026-03-14" }, Ct));
        Assert.Equal("First snow", custom.GetProperty("hallmark").GetProperty("label").GetString());
        Assert.Equal("First snow", custom.GetProperty("hallmark").GetProperty("title").GetString());
        Assert.False(custom.GetProperty("hallmark").GetProperty("starred").GetBoolean());

        var list = await client.GetFromJsonAsync<JsonElement>("/api/hallmarks", Ct);
        Assert.Single(list.EnumerateArray());
        var id = list[0].GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/hallmarks/{id}", Ct)).StatusCode);
    }

    private static async Task<string> ImportPhotoAsync(HttpClient client, string fixture)
    {
        var before = (await client.GetFromJsonAsync<JsonElement>("/api/media", Ct)).GetArrayLength();
        (await client.PostAsJsonAsync("/api/import/paths", new { paths = new[] { Fixture(fixture) } }, Ct)).EnsureSuccessStatusCode();
        var media = await WaitForAsync(client, "/api/media", m => m.GetArrayLength() == before + 1);
        return media.EnumerateArray().First(m => m.GetProperty("originalFileName").GetString() == fixture).GetProperty("id").GetString()!;
    }
}
