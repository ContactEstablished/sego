using Journey.Core.Templates;

namespace Journey.Api.Endpoints;

public static class TemplateEndpoints
{
    public static RouteGroupBuilder MapTemplateEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/templates");
        group.MapGet("/", (TemplateCatalog catalog) => catalog.All.Select(t => new { t.Key, t.Name }));
        group.MapGet("/{key}", (string key, TemplateCatalog catalog) =>
            catalog.Find(key) is { } t
                ? Results.Ok(t)
                : UserErrors.Problem("That journey type isn't available.", "Pick one of the journey types listed.", StatusCodes.Status404NotFound));
        return group;
    }
}
