using Journey.Api.Export;
using Journey.Api.Hosting;
using Journey.Api.Library;
using Journey.Core.Domain;
using Journey.Export;

namespace Journey.Api.Endpoints;

/// <summary>Build the Family or Public site into the library's exports folder, and open the result.</summary>
public static class ExportEndpoints
{
    public sealed record OpenRequest(string Name, bool Site);

    public static IEndpointRouteBuilder MapExportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/export");

        group.MapGet("/", async (LibrarySession session, ExportService exports, CancellationToken ct) =>
            session.IsOpen ? Results.Ok(await exports.StatusAsync(ct)) : UserErrors.NoLibrary());

        group.MapPost("/start", (ExportStartRequest request, LibrarySession session, ExportService exports) =>
        {
            if (!session.IsOpen) return UserErrors.NoLibrary();
            if (!Enum.IsDefined(request.Edition) || !Enum.IsDefined(request.Target))
            {
                return UserErrors.Problem("That isn't an edition the site knows.", "Choose Family or Public.");
            }

            return Results.Ok(exports.Start(request));
        });

        group.MapPost("/cancel", (ExportService exports) => Results.Ok(new { cancelled = exports.Cancel() }));

        // The studio's picture of a map (JPEG body), shown by sites opened from a folder.
        group.MapPut("/map-picture", async (HttpRequest http, MapFileKind kind, Guid mapFileId, string theme,
            double west, double south, double east, double north, int width, int height,
            LibrarySession session, ExportService exports, CancellationToken ct) =>
        {
            if (!session.IsOpen) return UserErrors.NoLibrary();
            try
            {
                await exports.SaveMapPictureAsync(new StaticMapImage(kind, mapFileId, theme, "", west, south, east, north, width, height), http.Body, ct);
                return Results.NoContent();
            }
            catch (ExportProblemException p)
            {
                return UserErrors.Problem(p.Message, p.WhatToDo, StatusCodes.Status422UnprocessableEntity);
            }
        });

        // Show a build in the file browser, or open its home page in the default browser.
        group.MapPost("/open", (OpenRequest request, LibrarySession session) =>
        {
            if (session.Root is not { } root) return UserErrors.NoLibrary();
            var builds = ExportService.Builds(root);
            if (!builds.Any(b => string.Equals(b.Name, request.Name, StringComparison.Ordinal)))
            {
                return UserErrors.Problem("That build isn't in the exports folder any more.", "Build the site again.", StatusCodes.Status404NotFound);
            }

            var folder = Path.Combine(root, "exports", request.Name);
            var target = request.Site ? Path.Combine(folder, "index.html") : folder;
            return FileBrowser.TryOpen(target)
                ? Results.NoContent()
                : UserErrors.Problem("It couldn't be opened.", $"Open it yourself in your file browser: {target}", StatusCodes.Status500InternalServerError);
        });

        return app;
    }
}
