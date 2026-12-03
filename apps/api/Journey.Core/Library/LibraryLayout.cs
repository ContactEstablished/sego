namespace Journey.Core.Library;

/// <summary>The folder layout inside a library (ARCHITECTURE.md §4). All DB paths are relative to the root.</summary>
public static class LibraryLayout
{
    public const string DatabaseFile = "journey.db";
    public const string MarkerFile = ".journey-library";

    public static readonly IReadOnlyList<string> Folders =
    [
        "originals",
        "derived/thumb",
        "derived/web",
        "inbox",
        "maps",
        "exports",
        "letters",
    ];

    public static string DatabasePath(string root) => Path.Combine(root, DatabaseFile);

    /// <summary>Converts an absolute path inside the library to a portable relative path (forward slashes).</summary>
    public static string ToRelative(string root, string absolutePath)
    {
        var relative = Path.GetRelativePath(root, absolutePath);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            throw new ArgumentException($"'{absolutePath}' is not inside the library folder.", nameof(absolutePath));
        }

        return relative.Replace('\\', '/');
    }

    public static string ToAbsolute(string root, string relativePath) =>
        Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
}
