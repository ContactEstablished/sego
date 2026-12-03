namespace Journey.Core.Configuration;

/// <summary>
/// Per-user app-data folder (settings, logs, keys, tokens). Never inside a library folder.
/// Windows: %APPDATA%\&lt;AppDataFolder&gt;; macOS: ~/Library/Application Support/&lt;AppDataFolder&gt;.
/// </summary>
public sealed class AppDataPaths
{
    public AppDataPaths(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        Root = Path.GetFullPath(root);
    }

    public string Root { get; }
    public string SettingsFile => Path.Combine(Root, "settings.json");
    public string LogsDir => Path.Combine(Root, "logs");
    public string KeysDir => Path.Combine(Root, "keys");

    public static AppDataPaths Default(AppConfig config) =>
        new(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create),
            config.AppDataFolder));

    public void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(LogsDir);
    }
}
