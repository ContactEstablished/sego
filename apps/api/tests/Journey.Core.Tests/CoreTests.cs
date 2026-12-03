using Journey.Core.Configuration;
using Journey.Core.Library;
using Journey.Core.Templates;

namespace Journey.Core.Tests;

public class CoreTests
{
    [Fact]
    public void Mission_template_is_embedded_and_parsed()
    {
        var mission = new TemplateCatalog().Find("mission");
        Assert.NotNull(mission);
        Assert.Equal("transfer", mission.Terms["chapter"]);
        Assert.Contains(mission.HallmarkTypes, h => h.Key == "baptism" && h.DefaultVisibility == "Family");
    }

    [Fact]
    public void App_config_is_embedded()
    {
        Assert.False(string.IsNullOrWhiteSpace(AppConfig.Current.AppName));
        Assert.Equal("com.example.journeystudio", AppConfig.Current.BundleId);
    }

    [Fact]
    public void Relative_paths_are_portable()
    {
        var root = Path.Combine(Path.GetTempPath(), "lib");
        var abs = Path.Combine(root, "originals", "2026", "01", "a.heic");
        var rel = LibraryLayout.ToRelative(root, abs);
        Assert.Equal("originals/2026/01/a.heic", rel);
        Assert.Equal(Path.GetFullPath(abs), LibraryLayout.ToAbsolute(root, rel));
        Assert.Throws<ArgumentException>(() => LibraryLayout.ToRelative(root, Path.Combine(Path.GetTempPath(), "elsewhere.jpg")));
    }

    [Fact]
    public void Settings_store_remembers_last_library()
    {
        using var tmp = new TempDir();
        var store = new AppSettingsStore(new AppDataPaths(tmp.Path));
        store.RememberLibrary(@"C:\a");
        store.RememberLibrary(@"C:\b");
        store.RememberLibrary(@"C:\a");
        var s = store.Load();
        Assert.Equal(@"C:\a", s.LastLibraryPath);
        Assert.Equal([@"C:\a", @"C:\b"], s.KnownLibraries);
    }
}
