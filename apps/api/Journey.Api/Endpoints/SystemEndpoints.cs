using Journey.Api.Library;
using Journey.Core.Configuration;

namespace Journey.Api.Endpoints;

public static class SystemEndpoints
{
    public sealed record HealthResponse(string Status, string App, string Version, bool LibraryOpen);

    public static RouteGroupBuilder MapSystemEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/system");

        group.MapGet("/health", (LibrarySession library) =>
            new HealthResponse("ok", AppConfig.Current.AppName, AppConfig.Current.Version, library.IsOpen));

        group.MapPost("/shutdown", (IHostApplicationLifetime lifetime) =>
        {
            // Respond first, then stop, so the caller sees a clean 202.
            _ = Task.Run(async () =>
            {
                await Task.Delay(100);
                lifetime.StopApplication();
            });
            return Results.Accepted();
        });

        return group;
    }
}
