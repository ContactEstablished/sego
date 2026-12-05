using Journey.Core.Domain;
using Journey.Core.Site;

namespace Journey.Export;

/// <summary>Where the exported folder will live. A website gets the zoomable map; a folder can't use it.</summary>
public enum ExportTarget { Website, Folder }

/// <summary>The built follower-site files (site.js, site.css) and the map label fonts.</summary>
public interface ISiteBundle
{
    /// <summary>Opens a bundle file ("site.js", "map-assets/fonts/…"), or null when it isn't there.</summary>
    Stream? Open(string path);

    /// <summary>Every file under a folder ("map-assets"), as bundle paths.</summary>
    IEnumerable<string> Files(string folder);
}

/// <summary>
/// A picture of an offline map, rendered by the studio at export time for sites opened from a folder
/// (where the zoomable map can't run). Bounds are exactly the picture's edges (Web Mercator).
/// </summary>
public sealed record StaticMapImage(
    MapFileKind Kind, Guid MapFileId, string Theme, string RelativePath,
    double West, double South, double East, double North, int Width, int Height);

public sealed record ExportRequest(
    string LibraryRoot,
    SiteInput Input,
    Edition Edition,
    ExportTarget Target,
    DateOnly Today,
    DateTime BuiltAtUtc,
    string Theme,
    ISiteBundle Bundle,
    IReadOnlyList<StaticMapImage> MapImages,
    string AppName,
    string AppVersion);

public sealed record ExportProgress(string Message, int Done, int Total);

/// <summary>Written as <c>.journey-export.json</c> in every export, so rebuilds know the folder is ours.</summary>
public sealed record ExportManifest(
    int Format, Edition Edition, ExportTarget Target, DateTime BuiltAtUtc, string AppVersion,
    long Bytes, int Files, int Letters, int Photos, int VoiceNotes, int Missing, bool ZoomableMap, bool MapPictures);

public sealed record ExportResult(string Folder, string FolderName, ExportManifest Manifest);

/// <summary>A problem the author can fix, in plain words (CLAUDE.md non-negotiable 7).</summary>
public sealed class ExportProblemException(string whatHappened, string whatToDo) : Exception(whatHappened)
{
    public string WhatToDo { get; } = whatToDo;
}
