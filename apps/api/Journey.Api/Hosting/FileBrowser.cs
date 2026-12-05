using System.Diagnostics;

namespace Journey.Api.Hosting;

/// <summary>Opens a folder in the system file browser, or a file in its default app.</summary>
public static class FileBrowser
{
    public static bool TryOpen(string path)
    {
        try
        {
            var opener = OperatingSystem.IsWindows() ? "explorer.exe" : OperatingSystem.IsMacOS() ? "open" : "xdg-open";
            using var _ = Process.Start(new ProcessStartInfo(opener) { ArgumentList = { path }, UseShellExecute = false });
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
