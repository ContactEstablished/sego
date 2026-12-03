using System.Text.Json;

namespace Journey.Core.Configuration;

public sealed class AppSettingsStore(AppDataPaths paths)
{
    private readonly Lock _gate = new();

    public AppSettings Load()
    {
        lock (_gate)
        {
            if (!File.Exists(paths.SettingsFile))
            {
                return new AppSettings();
            }

            try
            {
                var json = File.ReadAllText(paths.SettingsFile);
                return JsonSerializer.Deserialize<AppSettings>(json, JsonDefaults.Options) ?? new AppSettings();
            }
            catch (JsonException)
            {
                // A corrupt settings file must not stop the app from starting; start fresh.
                return new AppSettings();
            }
        }
    }

    public void Save(AppSettings settings)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(paths.Root);
            var tmp = paths.SettingsFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, JsonDefaults.Options));
            File.Move(tmp, paths.SettingsFile, overwrite: true);
        }
    }

    public AppSettings RememberLibrary(string libraryPath)
    {
        var current = Load();
        var known = current.KnownLibraries
            .Where(p => !string.Equals(p, libraryPath, StringComparison.OrdinalIgnoreCase))
            .Prepend(libraryPath)
            .ToList();
        var updated = current with { LastLibraryPath = libraryPath, KnownLibraries = known };
        Save(updated);
        return updated;
    }
}
