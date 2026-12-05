using System.Globalization;
using Journey.Api.Library;
using Journey.Core.Domain;
using Journey.Core.Templates;
using Journey.Data;
using Microsoft.EntityFrameworkCore;

namespace Journey.Api.Endpoints;

/// <summary>Editing the journey itself, its chapters (transfers) and the people in it.</summary>
public static class JourneyEndpoints
{
    public sealed record JourneyUpdate(
        string? PersonTitle, string PersonName, string JourneyName, string? MainCity, string? HomeCity,
        DateOnly StartDate, DateOnly? PlannedEndDate, string TimeZoneId, string? SiteTitle);

    public sealed record ChapterPersonDto(Guid PersonId, ChapterPersonRole Role);

    public sealed record ChapterDto(
        Guid Id, ChapterKind Kind, int? Number, string Name, DateOnly StartDate, DateOnly? EndDate,
        Guid? AreaId, string? Notes, IReadOnlyList<ChapterPersonDto> People);

    public sealed record ChapterInput(
        ChapterKind Kind, int? Number, string Name, DateOnly StartDate, DateOnly? EndDate, string? Notes,
        IReadOnlyList<ChapterPersonDto>? People);

    public sealed record PersonDto(Guid Id, string DisplayName, PersonRole Role, bool HideNameInPublic);

    public sealed record PersonInput(string DisplayName, PersonRole Role, bool HideNameInPublic);

    public static IEndpointRouteBuilder MapJourneyEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/journey", async (JourneyUpdate u, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            if (string.IsNullOrWhiteSpace(u.PersonName)) return UserErrors.Problem("The name is missing.", "Type the person's name.");
            if (string.IsNullOrWhiteSpace(u.JourneyName)) return UserErrors.Problem("The journey name is missing.", "Fill it in.");
            if (u.StartDate == default) return UserErrors.Problem("The start date is missing.", "Pick the start date.");
            if (u.PlannedEndDate is { } end && end < u.StartDate) return UserErrors.Problem("The end date is before the start date.", "Check both dates.");
            if (!TimeZoneInfo.TryFindSystemTimeZoneById(u.TimeZoneId, out _)) return UserErrors.Problem("That time zone isn't recognised.", "Pick the time zone from the list.");

            await using var db = session.CreateDbContext();
            var journey = await db.Journeys.FirstAsync(ct);
            journey.PersonTitle = Clean(u.PersonTitle);
            journey.PersonName = u.PersonName.Trim();
            journey.JourneyName = u.JourneyName.Trim();
            journey.MainCity = Clean(u.MainCity);
            journey.HomeCity = Clean(u.HomeCity);
            journey.StartDate = u.StartDate;
            journey.PlannedEndDate = u.PlannedEndDate;
            journey.TimeZoneId = u.TimeZoneId;
            journey.SiteTitle = Clean(u.SiteTitle);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        var chapters = app.MapGroup("/api/chapters");

        chapters.MapGet("/", async (LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            await using var db = session.CreateDbContext();
            return Results.Ok(await LoadChaptersAsync(db, ct));
        });

        // Defaults for the "Add transfer" form: next number, dates following the latest one.
        chapters.MapGet("/next", async (LibrarySession session, TemplateCatalog templates, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            await using var db = session.CreateDbContext();
            var journey = await db.Journeys.AsNoTracking().FirstAsync(ct);
            var existing = await db.Chapters.AsNoTracking().ToListAsync(ct);
            var weeks = await ChapterLengthWeeksAsync(db, templates.Find(journey.TemplateKey), ct);
            var s = ChapterPlanner.SuggestNext(existing, journey.StartDate, weeks);
            var term = templates.Find(journey.TemplateKey)?.Terms.GetValueOrDefault("chapter") ?? "chapter";
            var name = $"{char.ToUpper(term[0], CultureInfo.CurrentCulture)}{term[1..]} {s.Number}";
            return Results.Ok(new ChapterInput(s.Kind, s.Number, name, s.StartDate, s.EndDate, null, []));
        });

        chapters.MapPost("/", async (ChapterInput input, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            if (ChapterPlanner.Validate(input.Name, input.StartDate, input.EndDate) is { } p) return UserErrors.Problem(p.WhatHappened, p.WhatToDo);

            await using var db = session.CreateDbContext();
            var chapter = new Chapter { Name = input.Name.Trim(), Kind = input.Kind };
            Apply(chapter, input);
            db.Chapters.Add(chapter);
            if (await SetPeopleAsync(db, chapter, input.People, ct) is { } problem) return problem;
            await db.SaveChangesAsync(ct);
            return Results.Ok((await LoadChaptersAsync(db, ct)).First(c => c.Id == chapter.Id));
        });

        chapters.MapPut("/{id:guid}", async (Guid id, ChapterInput input, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            if (ChapterPlanner.Validate(input.Name, input.StartDate, input.EndDate) is { } p) return UserErrors.Problem(p.WhatHappened, p.WhatToDo);

            await using var db = session.CreateDbContext();
            var chapter = await db.Chapters.Include(c => c.People).FirstOrDefaultAsync(c => c.Id == id, ct);
            if (chapter is null) return Gone();
            Apply(chapter, input);
            if (await SetPeopleAsync(db, chapter, input.People, ct) is { } problem) return problem;
            await db.SaveChangesAsync(ct);
            return Results.Ok((await LoadChaptersAsync(db, ct)).First(c => c.Id == id));
        });

        chapters.MapDelete("/{id:guid}", async (Guid id, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            await using var db = session.CreateDbContext();
            // Letters and hallmarks keep existing; they just lose the link (SetNull in the schema).
            var deleted = await db.Chapters.Where(c => c.Id == id).ExecuteDeleteAsync(ct);
            return deleted == 0 ? Gone() : Results.NoContent();
        });

        var people = app.MapGroup("/api/people");

        people.MapGet("/", async (LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            await using var db = session.CreateDbContext();
            var list = await db.People.AsNoTracking().OrderBy(p => p.Role).ThenBy(p => p.DisplayName).ToListAsync(ct);
            return Results.Ok(list.Select(ToDto).ToList());
        });

        people.MapPost("/", async (PersonInput input, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            if (ValidatePerson(input) is { } problem) return problem;
            await using var db = session.CreateDbContext();
            var person = new Person { DisplayName = input.DisplayName.Trim(), Role = input.Role, HideNameInPublic = input.HideNameInPublic };
            db.People.Add(person);
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(person));
        });

        people.MapPut("/{id:guid}", async (Guid id, PersonInput input, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            if (ValidatePerson(input) is { } problem) return problem;
            await using var db = session.CreateDbContext();
            var person = await db.People.FirstOrDefaultAsync(p => p.Id == id, ct);
            if (person is null) return Gone();
            person.DisplayName = input.DisplayName.Trim();
            person.Role = input.Role;
            person.HideNameInPublic = input.HideNameInPublic;
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(person));
        });

        people.MapDelete("/{id:guid}", async (Guid id, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen) return NoLibrary();
            await using var db = session.CreateDbContext();
            // Removes them from any chapters too (cascade on ChapterPerson).
            var deleted = await db.People.Where(p => p.Id == id).ExecuteDeleteAsync(ct);
            return deleted == 0 ? Gone() : Results.NoContent();
        });

        return app;
    }

    private static void Apply(Chapter chapter, ChapterInput input)
    {
        chapter.Kind = input.Kind;
        chapter.Number = input.Number;
        chapter.Name = input.Name.Trim();
        chapter.StartDate = input.StartDate;
        chapter.EndDate = input.EndDate;
        chapter.Notes = Clean(input.Notes);
    }

    private static async Task<IResult?> SetPeopleAsync(JourneyDbContext db, Chapter chapter, IReadOnlyList<ChapterPersonDto>? wanted, CancellationToken ct)
    {
        var list = (wanted ?? []).GroupBy(p => p.PersonId).Select(g => g.First()).ToList();
        var ids = list.Select(p => p.PersonId).ToList();
        var known = await db.People.Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct);
        if (known.Count != ids.Count)
        {
            return UserErrors.Problem("One of those people is no longer in the list.", "Refresh the page and pick them again.");
        }

        chapter.People.RemoveAll(cp => !ids.Contains(cp.PersonId));
        foreach (var p in list)
        {
            var existing = chapter.People.FirstOrDefault(cp => cp.PersonId == p.PersonId);
            if (existing is null)
            {
                chapter.People.Add(new ChapterPerson { ChapterId = chapter.Id, PersonId = p.PersonId, Role = p.Role });
            }
            else
            {
                existing.Role = p.Role;
            }
        }

        return null;
    }

    private static async Task<List<ChapterDto>> LoadChaptersAsync(JourneyDbContext db, CancellationToken ct)
    {
        var list = await db.Chapters.AsNoTracking().Include(c => c.People).ToListAsync(ct);
        return list
            .OrderBy(c => c.StartDate).ThenBy(c => c.Kind).ThenBy(c => c.Number)
            .Select(c => new ChapterDto(c.Id, c.Kind, c.Number, c.Name, c.StartDate, c.EndDate, c.AreaId, c.Notes,
                c.People.Select(p => new ChapterPersonDto(p.PersonId, p.Role)).ToList()))
            .ToList();
    }

    private static async Task<int> ChapterLengthWeeksAsync(JourneyDbContext db, JourneyTemplate? template, CancellationToken ct)
    {
        var value = await db.Settings.AsNoTracking().Where(s => s.Key == "chapterLengthWeeks").Select(s => s.Value).FirstOrDefaultAsync(ct);
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var weeks)
            ? weeks
            : template?.Defaults.ChapterLengthWeeks ?? 6;
    }

    private static IResult? ValidatePerson(PersonInput input)
    {
        if (string.IsNullOrWhiteSpace(input.DisplayName)) return UserErrors.Problem("The name is missing.", "Type the name the way it should appear.");
        if (input.DisplayName.Trim().Length > 200) return UserErrors.Problem("That name is too long.", "Keep it under 200 characters.");
        return null;
    }

    private static PersonDto ToDto(Person p) => new(p.Id, p.DisplayName, p.Role, p.HideNameInPublic);

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static IResult NoLibrary() =>
        UserErrors.Problem("No journey library is open.", "Finish Setup, or open your library folder from Settings.", StatusCodes.Status409Conflict);

    private static IResult Gone() =>
        UserErrors.Problem("That item is no longer in the library.", "Refresh the page.", StatusCodes.Status404NotFound);
}
