using System.Text.Json;
using Journey.Api.Jobs;
using Journey.Api.Library;
using Journey.Core.Domain;
using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Journey.Api.Endpoints;

public static class JobEndpoints
{
    public sealed record ImportPathsRequest(IReadOnlyList<string>? Paths);

    public sealed record UploadResult(int Saved, IReadOnlyList<string> Skipped);

    /// <summary>Big enough for long phone videos; uploads are only used in browser dev mode.</summary>
    private const long MaxUploadBytes = 4L * 1024 * 1024 * 1024;

    public static IEndpointRouteBuilder MapJobEndpoints(this IEndpointRouteBuilder app)
    {
        var jobs = app.MapGroup("/api/jobs");

        jobs.MapGet("/", async (ImportJobService service, CancellationToken ct) =>
            Results.Ok(await service.RecentAsync(20, ct)));

        jobs.MapPost("/{id:guid}/cancel", async (Guid id, ImportJobService service, CancellationToken ct) =>
            await service.CancelAsync(id, ct)
                ? Results.Accepted()
                : UserErrors.Problem("That import has already finished.", "Nothing to stop.", StatusCodes.Status409Conflict));

        // Server-Sent Events: one "job" event per progress update. EventSource reconnects by itself.
        jobs.MapGet("/stream", async (HttpContext http, JobHub hub, IOptions<HttpJsonOptions> json, CancellationToken ct) =>
        {
            http.Response.Headers.ContentType = "text/event-stream";
            http.Response.Headers.CacheControl = "no-store";
            http.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpResponseBodyFeature>()?.DisableBuffering();

            var (id, reader) = hub.Subscribe();
            try
            {
                await http.Response.WriteAsync(": connected\n\n", ct);
                await http.Response.Body.FlushAsync(ct);
                while (!ct.IsCancellationRequested)
                {
                    using var heartbeat = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    heartbeat.CancelAfter(TimeSpan.FromSeconds(15));
                    try
                    {
                        var job = await reader.ReadAsync(heartbeat.Token);
                        var data = JsonSerializer.Serialize(job, json.Value.SerializerOptions);
                        await http.Response.WriteAsync($"event: job\ndata: {data}\n\n", ct);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        await http.Response.WriteAsync(": keep-alive\n\n", ct);
                    }

                    await http.Response.Body.FlushAsync(ct);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (System.Threading.Channels.ChannelClosedException)
            {
            }
            finally
            {
                hub.Unsubscribe(id);
            }
        });

        var import = app.MapGroup("/api/import");

        // Desktop drag-and-drop: the window hands us real file/folder paths. We copy, never move.
        import.MapPost("/paths", async (ImportPathsRequest request, ImportJobService service, LibrarySession session, CancellationToken ct) =>
        {
            if (!session.IsOpen)
            {
                return NoLibrary();
            }

            var paths = (request.Paths ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
            var missing = paths.Where(p => !File.Exists(p) && !Directory.Exists(p)).ToList();
            if (paths.Count == 0 || missing.Count == paths.Count)
            {
                return UserErrors.Problem("Those files couldn't be found.", "They may have been moved or be on a drive that's no longer connected. Find them and drop them again.");
            }

            var job = await service.StartAsync(paths.Except(missing), MediaSource.Manual, moveToImported: false, ct);
            return job.Total == 0
                ? UserErrors.Problem("There was nothing new to import there.", "Those files are already being imported, or the folder is empty.")
                : Results.Accepted($"/api/jobs/{job.Id}", job);
        });

        // Browser mode: files are uploaded straight into inbox/, where the inbox watcher picks them up.
        import.MapPost("/upload", async (HttpRequest request, LibrarySession session, CancellationToken ct) =>
        {
            var root = session.Root;
            if (root is null)
            {
                return NoLibrary();
            }

            if (!request.HasFormContentType)
            {
                return UserErrors.Problem("No files were received.", "Drag photos onto the window, or use the Add photos button.");
            }

            var form = await request.ReadFormAsync(ct);
            var inbox = Path.Combine(root, "inbox");
            Directory.CreateDirectory(inbox);
            var skipped = new List<string>();
            var saved = 0;
            foreach (var file in form.Files)
            {
                var name = Path.GetFileName(file.FileName);
                if (string.IsNullOrWhiteSpace(name) || name.StartsWith('.') || !(MediaTypes.IsSupported(name) || MediaTypes.IsEmail(name)))
                {
                    skipped.Add(name);
                    continue;
                }

                // Write under a hidden name first so the watcher never sees a half-written file.
                var temp = Path.Combine(inbox, $".{Guid.NewGuid():N}.uploading");
                await using (var output = File.Create(temp))
                {
                    await file.CopyToAsync(output, ct);
                }

                File.Move(temp, UniqueInInbox(inbox, name));
                saved++;
            }

            return Results.Ok(new UploadResult(saved, skipped));
        })
        .WithMetadata(new RequestSizeLimitAttribute(MaxUploadBytes))
        .WithMetadata(new RequestFormLimitsAttribute { MultipartBodyLengthLimit = MaxUploadBytes });

        return app;
    }

    private static IResult NoLibrary() =>
        UserErrors.Problem("No journey library is open.", "Finish Setup, or open your library folder from Settings.", StatusCodes.Status409Conflict);

    private static string UniqueInInbox(string inbox, string name)
    {
        var dest = Path.Combine(inbox, name);
        var stem = Path.GetFileNameWithoutExtension(name);
        var ext = Path.GetExtension(name);
        for (var n = 2; File.Exists(dest); n++)
        {
            dest = Path.Combine(inbox, $"{stem} ({n}){ext}");
        }

        return dest;
    }
}
