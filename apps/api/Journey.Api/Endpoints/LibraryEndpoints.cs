using System.Text.Json;
using Journey.Api.Library;
using Journey.Core.Configuration;
using Journey.Core.Domain;
using Journey.Core.Templates;
using Journey.Data;
using Microsoft.EntityFrameworkCore;

namespace Journey.Api.Endpoints;

public static class LibraryEndpoints
{
    public sealed record JourneyDetails(
        string TemplateKey,
        string? PersonTitle,
        string PersonName,
        string JourneyName,
        string? MainCity,
        string? HomeCity,
        DateOnly StartDate,
        int? LengthMonths,
        int? ChapterLengthWeeks,
        string TimeZoneId,
        string? SiteTitle);

    public sealed record CreateLibraryRequest(string Path, JourneyDetails Journey);

    public sealed record OpenLibraryRequest(string Path);

    public sealed record JourneySummary(
        Guid Id, string TemplateKey, string? PersonTitle, string PersonName, string JourneyName,
        string? MainCity, string? HomeCity, DateOnly StartDate, DateOnly? PlannedEndDate, string TimeZoneId,
        string? SiteTitle, string? ThemeJson,
        double? MainCityLat, double? MainCityLon, double? HomeLat, double? HomeLon);

    public sealed record LibraryStatus(bool Open, string? Path, JourneySummary? Journey, string SuggestedParent);

    public static RouteGroupBuilder MapLibraryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/library");

        group.MapGet("/", async (LibrarySession session, CancellationToken ct) =>
        {
            JourneySummary? journey = null;
            if (session.IsOpen)
            {
                await using var db = session.CreateDbContext();
                journey = await db.Journeys.AsNoTracking().Select(ToSummary).FirstOrDefaultAsync(ct);
            }

            return new LibraryStatus(session.IsOpen, session.Root, journey, SuggestedParent());
        });

        group.MapPost("/create", async (CreateLibraryRequest request, LibrarySession session, TemplateCatalog templates, CancellationToken ct) =>
        {
            if (Validate(request.Journey, templates) is { } problem)
            {
                return problem;
            }

            var d = request.Journey;
            var template = templates.Find(d.TemplateKey)!;
            var months = d.LengthMonths ?? template.Defaults.LengthMonths;
            var journey = new JourneyInfo
            {
                TemplateKey = template.Key,
                PersonTitle = Clean(d.PersonTitle),
                PersonName = d.PersonName.Trim(),
                JourneyName = d.JourneyName.Trim(),
                MainCity = Clean(d.MainCity),
                HomeCity = Clean(d.HomeCity),
                StartDate = d.StartDate,
                PlannedEndDate = months is { } m ? d.StartDate.AddMonths(m) : null,
                TimeZoneId = d.TimeZoneId,
                SiteTitle = Clean(d.SiteTitle),
                ThemeJson = JsonSerializer.Serialize(new { theme = AppConfig.Current.DefaultTheme, accent = AppConfig.Current.DefaultAccent }),
            };

            try
            {
                var result = await LibraryService.CreateAsync(request.Path, journey, ct);
                await using (var db = new JourneyDbContext(JourneyDbContext.OptionsFor(Core.Library.LibraryLayout.DatabasePath(result.Root))))
                {
                    db.Settings.Add(new Setting { Key = "chapterLengthWeeks", Value = (d.ChapterLengthWeeks ?? template.Defaults.ChapterLengthWeeks).ToString(System.Globalization.CultureInfo.InvariantCulture) });
                    foreach (var pre in template.PreChapters)
                    {
                        if (Enum.TryParse<ChapterKind>(pre.Kind, out var kind))
                        {
                            db.Chapters.Add(new Chapter { Kind = kind, Name = pre.Name, StartDate = d.StartDate });
                        }
                    }

                    await db.SaveChangesAsync(ct);
                }

                session.SetOpen(result.Root);
                return Results.Ok(new { path = result.Root });
            }
            catch (LibraryException ex)
            {
                return UserErrors.From(ex);
            }
        });

        group.MapPost("/open", async (OpenLibraryRequest request, LibrarySession session, CancellationToken ct) =>
        {
            try
            {
                var result = await LibraryService.OpenAsync(request.Path, ct);
                session.SetOpen(result.Root);
                return Results.Ok(new { path = result.Root, backup = result.BackupPath });
            }
            catch (LibraryException ex)
            {
                return UserErrors.From(ex);
            }
        });

        // Opens the library (or a folder inside it) in Explorer / Finder. Local machine only, by design.
        group.MapPost("/reveal", (RevealRequest request, LibrarySession session) =>
        {
            var root = session.Root;
            if (root is null)
            {
                return UserErrors.Problem("No journey library is open.", "Finish Setup, or open your library folder from Settings.", StatusCodes.Status409Conflict);
            }

            var folder = request.What switch
            {
                "inbox" => System.IO.Path.Combine(root, "inbox"),
                "exports" => System.IO.Path.Combine(root, "exports"),
                _ => root,
            };
            Directory.CreateDirectory(folder);
            try
            {
                var opener = OperatingSystem.IsWindows() ? "explorer.exe" : OperatingSystem.IsMacOS() ? "open" : "xdg-open";
                using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(opener) { ArgumentList = { folder }, UseShellExecute = false });
                return Results.NoContent();
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                return UserErrors.Problem("The folder couldn't be opened.", $"Open it yourself in your file browser: {folder}", StatusCodes.Status500InternalServerError);
            }
        });

        return group;
    }

    public sealed record RevealRequest(string? What);

    private static readonly System.Linq.Expressions.Expression<Func<JourneyInfo, JourneySummary>> ToSummary = j =>
        new JourneySummary(j.Id, j.TemplateKey, j.PersonTitle, j.PersonName, j.JourneyName, j.MainCity, j.HomeCity,
            j.StartDate, j.PlannedEndDate, j.TimeZoneId, j.SiteTitle, j.ThemeJson,
            j.MainCityLat, j.MainCityLon, j.HomeLat, j.HomeLon);

    private static IResult? Validate(JourneyDetails d, TemplateCatalog templates)
    {
        if (templates.Find(d.TemplateKey) is null)
        {
            return UserErrors.Problem("That journey type isn't available.", "Go back to step 1 and pick a journey type.");
        }

        if (string.IsNullOrWhiteSpace(d.PersonName))
        {
            return UserErrors.Problem("The name is missing.", "Go back to step 1 and type the person's name.");
        }

        if (string.IsNullOrWhiteSpace(d.JourneyName))
        {
            return UserErrors.Problem("The journey name is missing.", "Go back to step 1 and fill it in.");
        }

        if (d.StartDate == default)
        {
            return UserErrors.Problem("The start date is missing.", "Go back to step 1 and pick a start date.");
        }

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(d.TimeZoneId, out _))
        {
            return UserErrors.Problem("That time zone isn't recognised.", "Go back to step 1 and pick the time zone from the list.");
        }

        return null;
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Where new libraries go by default: Documents/&lt;AppName&gt; Libraries.</summary>
    private static string SuggestedParent() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), $"{AppConfig.Current.AppName} Libraries");
}
