using Journey.Api.Library;
using Journey.Api.Maps;
using Journey.Core.Domain;
using Journey.Core.Library;
using Microsoft.EntityFrameworkCore;

namespace Journey.Api.Endpoints;

/// <summary>Offline maps: plan a box (exact size), download in the background, serve with range support.</summary>
public static class MapEndpoints
{
    public sealed record MapsStatus(IReadOnlyList<MapFileDto> Files, MapJobDto Job);

    public sealed record PlanRequest(MapFileKind Kind, MapBoxRequest? City);

    public static IEndpointRouteBuilder MapMapEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/maps");

        group.MapGet("/", async (LibrarySession session, MapService maps, CancellationToken ct) =>
        {
            if (!session.IsOpen) return UserErrors.NoLibrary();
            await using var db = session.CreateDbContext();
            var files = await db.MapFiles.AsNoTracking().OrderBy(f => f.Kind).ToListAsync(ct);
            return Results.Ok(new MapsStatus(files.Select(MapService.ToDto).ToList(), maps.Job));
        });

        group.MapPost("/plan", async (PlanRequest request, LibrarySession session, MapService maps, CancellationToken ct) =>
        {
            if (!session.IsOpen) return UserErrors.NoLibrary();
            try
            {
                return Results.Ok(await maps.PlanAsync(request.Kind, request.City, ct));
            }
            catch (MapProblemException p)
            {
                return UserErrors.Problem(p.Message, p.WhatToDo, StatusCodes.Status422UnprocessableEntity);
            }
        });

        group.MapPost("/download", (MapDownloadRequest request, LibrarySession session, MapService maps) =>
        {
            if (!session.IsOpen) return UserErrors.NoLibrary();
            try
            {
                return Results.Ok(maps.Start(request));
            }
            catch (MapProblemException p)
            {
                return UserErrors.Problem(p.Message, p.WhatToDo);
            }
        });

        group.MapPost("/cancel", (MapService maps) => Results.Ok(new { cancelled = maps.Cancel() }));

        group.MapGet("/files/{id:guid}", async (Guid id, LibrarySession session, CancellationToken ct) =>
        {
            if (session.Root is not { } root) return UserErrors.NoLibrary();
            await using var db = session.CreateDbContext();
            var file = await db.MapFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, ct);
            if (file is null) return UserErrors.Gone();
            var path = LibraryLayout.ToAbsolute(root, file.RelativePath);
            if (!File.Exists(path))
            {
                return UserErrors.Problem("The offline map file is missing from the library folder.",
                    "Download the map again from Areas & transfers.", StatusCodes.Status404NotFound);
            }
            // The map viewer reads the file in pieces (HTTP range requests).
            return Results.File(path, "application/octet-stream", enableRangeProcessing: true);
        });

        return app;
    }
}
