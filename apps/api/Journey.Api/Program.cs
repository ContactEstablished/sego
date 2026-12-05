using System.Globalization;
using System.Text.Json.Serialization;
using Journey.Api.Endpoints;
using Journey.Api.Hosting;
using Journey.Api.Jobs;
using Journey.Api.Library;
using Journey.Api.Maps;
using Journey.Api.Security;
using Journey.Core.Configuration;
using Journey.Core.Templates;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.StaticFiles;
using Journey.Api.Export;
using Journey.Export;
using Microsoft.Extensions.FileProviders;
using Serilog;

if (args.Length > 0 && args[0] == "--self-test")
{
    return SelfTest.Run(args);
}

var options = SidecarOptions.Parse(args);

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});

builder.Host.UseSerilog((_, services, cfg) =>
{
    var appData = services.GetRequiredService<AppDataPaths>();
    cfg.MinimumLevel.Information()
       .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
       .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning)
       .WriteTo.File(Path.Combine(appData.LogsDir, "api-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14, formatProvider: CultureInfo.InvariantCulture);
    if (options.Dev)
    {
        // In sidecar mode stdout is reserved for the READY handshake line.
        cfg.WriteTo.Console(formatProvider: CultureInfo.InvariantCulture);
    }
});

builder.WebHost.ConfigureKestrel(k => k.Listen(System.Net.IPAddress.Loopback, options.Port));

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(options);
builder.Services.AddSingleton(_ =>
{
    var dir = options.AppDataDir ?? Environment.GetEnvironmentVariable("JOURNEY_APP_DATA");
    var paths = string.IsNullOrWhiteSpace(dir) ? AppDataPaths.Default(AppConfig.Current) : new AppDataPaths(dir);
    paths.EnsureCreated();
    return paths;
});
builder.Services.AddSingleton<AppSettingsStore>();
builder.Services.AddSingleton<LaunchToken>();
builder.Services.AddSingleton<TemplateCatalog>();
builder.Services.AddSingleton<LibrarySession>();
builder.Services.AddHostedService<ParentProcessWatchdog>();
builder.Services.AddSingleton<JobHub>();
builder.Services.AddSingleton<ImportJobService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<ImportJobService>());
builder.Services.AddSingleton<InboxWatcher>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<InboxWatcher>());
// Offline map downloads: the only outgoing requests besides Google (when connected) and updates.
builder.Services.AddHttpClient(RemoteMapSource.ClientName, c =>
{
    c.Timeout = TimeSpan.FromMinutes(2);
    c.DefaultRequestHeaders.UserAgent.ParseAdd($"JourneyStudio/{AppConfig.Current.Version} (offline map download)");
});
builder.Services.AddSingleton(LocalMapSource.For);
builder.Services.AddSingleton<MapService>();
// The exported site is made from the embedded classic-script build, or apps/web in development.
var ui = new ManifestEmbeddedFileProvider(typeof(Program).Assembly, "wwwroot");
builder.Services.AddSingleton<ISiteBundle>(options.WebDir is { } webDir ? SiteBundle.FromWebDir(webDir) : SiteBundle.Embedded(ui));
builder.Services.AddSingleton<ExportService>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseMiddleware<LocalAccessMiddleware>();

// The built Vue app is embedded in the executable (see Journey.Api.csproj); `ui` is created above.
// Map label fonts are .pbf glyph files, which the default type list doesn't know (it would 404 them).
var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".pbf"] = "application/x-protobuf";
app.UseStaticFiles(new StaticFileOptions { FileProvider = ui, ContentTypeProvider = contentTypes });

app.MapSystemEndpoints();
app.MapTemplateEndpoints();
app.MapLibraryEndpoints();
app.MapJobEndpoints();
app.MapMediaEndpoints();
app.MapJourneyEndpoints();
app.MapLetterEndpoints();
app.MapHallmarkEndpoints();
app.MapSiteEndpoints();
app.MapAreaEndpoints();
app.MapMapEndpoints();
app.MapExportEndpoints();

app.MapGet("/", () => ui.GetFileInfo("studio.html").Exists
    ? Results.Redirect("/studio.html")
    : Results.Text(
        "The app's screens haven't been built into this copy. Developers: run scripts/dev to use the Vite dev server.",
        "text/plain"));

await app.Services.GetRequiredService<LibrarySession>().TryOpenLastAsync(CancellationToken.None);

await app.StartAsync();

// Kestrel always has an address. The in-memory test server has none; there's nobody to hand-shake
// with there, and throwing here would race the test host's startup (seen on macOS CI).
var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault();
if (address is not null)
{
    var url = address.Replace("[::1]", "127.0.0.1", StringComparison.Ordinal).TrimEnd('/');
    var token = app.Services.GetRequiredService<LaunchToken>();

    // The handshake line the desktop shell waits for. Keep the format stable.
    Console.Out.WriteLine($"READY {url} token={token.Value}");
    Console.Out.Flush();
}

await app.WaitForShutdownAsync();
await Log.CloseAndFlushAsync();
return 0;

public partial class Program;
