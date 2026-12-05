using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Journey.Api.Tests;

[Collection("api")]
public class JourneyApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<HttpClient> NewLibraryAsync()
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
        return client;
    }

    [Fact]
    public async Task Journey_details_can_be_edited_with_plain_errors()
    {
        var client = await NewLibraryAsync();
        var ok = await client.PutAsJsonAsync("/api/journey", new
        {
            personTitle = "Title", personName = "New Name", journeyName = "New Journey", mainCity = "City",
            homeCity = (string?)null, startDate = "2026-01-12", plannedEndDate = "2028-01-12", timeZoneId = "Europe/Paris", siteTitle = "Site",
        }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);

        var status = await client.GetFromJsonAsync<JsonElement>("/api/library", Ct);
        var journey = status.GetProperty("journey");
        Assert.Equal("New Name", journey.GetProperty("personName").GetString());
        Assert.Equal("Europe/Paris", journey.GetProperty("timeZoneId").GetString());
        Assert.Equal("2026-01-12", journey.GetProperty("startDate").GetString());

        var bad = await client.PutAsJsonAsync("/api/journey", new
        {
            personName = "X", journeyName = "Y", startDate = "2026-01-12", plannedEndDate = "2025-01-01", timeZoneId = "Europe/Paris",
        }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var problem = await bad.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("The end date is before the start date.", problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Chapters_and_companions_round_trip()
    {
        var client = await NewLibraryAsync();

        // Setup created the template's pre-chapters (call + training).
        var chapters = await client.GetFromJsonAsync<JsonElement>("/api/chapters", Ct);
        Assert.Equal(2, chapters.GetArrayLength());

        var person = await (await client.PostAsJsonAsync("/api/people", new { displayName = "Companion A", role = "Companion", hideNameInPublic = true }, Ct))
            .Content.ReadFromJsonAsync<JsonElement>(Ct);
        var personId = person.GetProperty("id").GetString();

        var next = await client.GetFromJsonAsync<JsonElement>("/api/chapters/next", Ct);
        Assert.Equal("Transfer 1", next.GetProperty("name").GetString());
        Assert.Equal("2026-01-05", next.GetProperty("startDate").GetString());
        Assert.Equal("2026-02-15", next.GetProperty("endDate").GetString());

        var created = await client.PostAsJsonAsync("/api/chapters", new
        {
            kind = "Transfer", number = 1, name = "Transfer 1", startDate = "2026-01-05", endDate = "2026-02-15",
            notes = "  ", people = new[] { new { personId, role = "Trainer" } },
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var chapter = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var chapterId = chapter.GetProperty("id").GetString();
        Assert.Equal("Trainer", chapter.GetProperty("people")[0].GetProperty("role").GetString());
        Assert.Equal(JsonValueKind.Null, chapter.GetProperty("notes").ValueKind);

        next = await client.GetFromJsonAsync<JsonElement>("/api/chapters/next", Ct);
        Assert.Equal("Transfer 2", next.GetProperty("name").GetString());
        Assert.Equal("2026-02-16", next.GetProperty("startDate").GetString());

        var edited = await client.PutAsJsonAsync($"/api/chapters/{chapterId}", new
        {
            kind = "Transfer", number = 1, name = "Transfer 1", startDate = "2026-01-05", endDate = "2026-02-20",
            people = Array.Empty<object>(),
        }, Ct);
        edited.EnsureSuccessStatusCode();
        Assert.Equal(0, (await edited.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("people").GetArrayLength());

        var badDates = await client.PutAsJsonAsync($"/api/chapters/{chapterId}", new
        {
            kind = "Transfer", name = "Transfer 1", startDate = "2026-01-05", endDate = "2025-12-01",
        }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, badDates.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/chapters/{chapterId}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/chapters/{chapterId}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Deleting_a_person_removes_them_from_chapters()
    {
        var client = await NewLibraryAsync();
        var person = await (await client.PostAsJsonAsync("/api/people", new { displayName = "Leader B", role = "Leader", hideNameInPublic = false }, Ct))
            .Content.ReadFromJsonAsync<JsonElement>(Ct);
        var personId = person.GetProperty("id").GetString();
        var chapter = await (await client.PostAsJsonAsync("/api/chapters", new
        {
            kind = "Transfer", number = 1, name = "Transfer 1", startDate = "2026-01-05",
            people = new[] { new { personId, role = "Leader" } },
        }, Ct)).Content.ReadFromJsonAsync<JsonElement>(Ct);

        var renamed = await client.PutAsJsonAsync($"/api/people/{personId}", new { displayName = "Leader C", role = "Leader", hideNameInPublic = true }, Ct);
        Assert.True((await renamed.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("hideNameInPublic").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/people/{personId}", Ct)).StatusCode);
        var chapters = await client.GetFromJsonAsync<JsonElement>("/api/chapters", Ct);
        var after = chapters.EnumerateArray().Single(c => c.GetProperty("id").GetString() == chapter.GetProperty("id").GetString());
        Assert.Equal(0, after.GetProperty("people").GetArrayLength());

        var empty = await client.PostAsJsonAsync("/api/people", new { displayName = " ", role = "Member", hideNameInPublic = false }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
    }
}
