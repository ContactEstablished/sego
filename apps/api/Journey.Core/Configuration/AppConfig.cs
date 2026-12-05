using System.Text.Json;

namespace Journey.Core.Configuration;

/// <summary>White-label settings read from the embedded <c>app.config.json</c>.</summary>
public sealed record AppConfig(
    string AppName,
    string BundleId,
    string AppDataFolder,
    string Version,
    string DefaultTheme,
    string? DefaultAccent,
    string DefaultTemplate,
    string? MapBuildsUrl = null,
    string? MapBuildBaseUrl = null,
    int MapTileSchemaMajor = 4)
{
    private static readonly Lazy<AppConfig> LazyCurrent = new(Load);

    public static AppConfig Current => LazyCurrent.Value;

    private static AppConfig Load()
    {
        using var stream = typeof(AppConfig).Assembly.GetManifestResourceStream("app.config.json")
            ?? throw new InvalidOperationException("app.config.json is not embedded in Journey.Core.");
        var config = JsonSerializer.Deserialize<AppConfig>(stream, JsonDefaults.Options)
            ?? throw new InvalidOperationException("app.config.json is empty.");
        return config;
    }
}
