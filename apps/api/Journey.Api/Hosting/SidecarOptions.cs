using System.Globalization;

namespace Journey.Api.Hosting;

/// <summary>
/// Command-line options. Tauri starts the sidecar with
/// <c>journey-api --port 0 --parent-pid &lt;pid&gt; [--app-data &lt;dir&gt;]</c>.
/// <c>--dev</c> (browser development) disables the token check for localhost.
/// <c>--map-source &lt;file.pmtiles&gt;</c> (only with --dev, for end-to-end tests) cuts maps from a local
/// file instead of downloading them. <c>--web-dir &lt;apps/web&gt;</c> (only with --dev) exports the site from
/// <c>dist-export/</c> and <c>public/</c> there instead of the files embedded in a packaged build.
/// </summary>
public sealed record SidecarOptions
{
    public int Port { get; init; }
    public int? ParentPid { get; init; }
    public bool Dev { get; init; }
    public string? AppDataDir { get; init; }
    public string? MapSource { get; init; }
    public string? WebDir { get; init; }

    public static SidecarOptions Parse(IReadOnlyList<string> args)
    {
        var options = new SidecarOptions();
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            string Next() => i + 1 < args.Count ? args[++i] : throw new ArgumentException($"Missing value after {arg}.");

            options = arg switch
            {
                "--port" => options with { Port = int.Parse(Next(), CultureInfo.InvariantCulture) },
                "--parent-pid" => options with { ParentPid = int.Parse(Next(), CultureInfo.InvariantCulture) },
                "--app-data" => options with { AppDataDir = Next() },
                "--dev" => options with { Dev = true },
                "--map-source" => options with { MapSource = Next() },
                "--web-dir" => options with { WebDir = Next() },
                _ => options, // ignore unknown args (ASP.NET config switches etc.)
            };
        }

        if (options.Port is < 0 or > 65535)
        {
            throw new ArgumentException("--port must be between 0 and 65535.");
        }

        if (options.MapSource is not null && !options.Dev)
        {
            throw new ArgumentException("--map-source is only for development (--dev).");
        }

        if (options.WebDir is not null && !options.Dev)
        {
            throw new ArgumentException("--web-dir is only for development (--dev).");
        }

        return options;
    }
}
