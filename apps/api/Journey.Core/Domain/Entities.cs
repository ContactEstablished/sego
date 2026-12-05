namespace Journey.Core.Domain;

// EF Core entities (ARCHITECTURE.md §5). Ids are version-7 GUIDs: sortable, and safe to use in
// file names and exported URLs without leaking row counts.

public sealed class JourneyInfo
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string TemplateKey { get; set; }
    public string? PersonTitle { get; set; }
    public required string PersonName { get; set; }
    public required string JourneyName { get; set; }
    public string? MainCity { get; set; }
    public double? MainCityLat { get; set; }
    public double? MainCityLon { get; set; }
    public string? HomeCity { get; set; }
    public double? HomeLat { get; set; }
    public double? HomeLon { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? PlannedEndDate { get; set; }
    public required string TimeZoneId { get; set; }
    public string? ThemeJson { get; set; }
    public string? SiteTitle { get; set; }
}

public sealed class Area
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string Name { get; set; }
    public string? Color { get; set; }
    /// <summary>One GeoJSON Polygon geometry (lon/lat).</summary>
    public string? PolygonGeoJson { get; set; }
    /// <summary>A point inside the polygon (label point; where area-placed items go).</summary>
    public double? CentroidLat { get; set; }
    public double? CentroidLon { get; set; }
    public List<Chapter> Chapters { get; } = [];
}

public sealed class Chapter
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public ChapterKind Kind { get; set; }
    public int? Number { get; set; }
    public required string Name { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public Guid? AreaId { get; set; }
    public Area? Area { get; set; }
    /// <summary>For chapters outside the city map (e.g. the training place): a named place from the place list.</summary>
    public string? PlaceName { get; set; }
    public double? PlaceLat { get; set; }
    public double? PlaceLon { get; set; }
    public string? Notes { get; set; }
    public List<ChapterPerson> People { get; } = [];
}

public sealed class Person
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string DisplayName { get; set; }
    public PersonRole Role { get; set; }
    public bool HideNameInPublic { get; set; }
}

public sealed class ChapterPerson
{
    public Guid ChapterId { get; set; }
    public Chapter? Chapter { get; set; }
    public Guid PersonId { get; set; }
    public Person? Person { get; set; }
    public ChapterPersonRole Role { get; set; }
}

public sealed class MediaItem
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string Sha256 { get; set; }
    /// <summary>Path relative to the library root, with forward slashes.</summary>
    public required string RelativePath { get; set; }
    public required string OriginalFileName { get; set; }
    public MediaKind Kind { get; set; }
    public required string MimeType { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public long? DurationMs { get; set; }
    public DateTime? TakenAtUtc { get; set; }
    public int? TakenOffsetMinutes { get; set; }
    public double? Lat { get; set; }
    public double? Lon { get; set; }
    public LocationSource LocationSource { get; set; }
    /// <summary>The area the location came from (AreaByDate or a manual "Place in area").</summary>
    public Guid? AreaId { get; set; }
    public MediaSource Source { get; set; }
    public string? GoogleMediaId { get; set; }
    public string? Caption { get; set; }
    public bool Starred { get; set; }
    public Visibility Visibility { get; set; } = Visibility.Family;
    public DateTime ImportedAtUtc { get; set; } = DateTime.UtcNow;
    public bool Hidden { get; set; }
}

public sealed class Letter
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public int WeekNumber { get; set; }
    public DateOnly PDayDate { get; set; }
    public required string Title { get; set; }
    public string BodyMarkdown { get; set; } = "";
    public Guid? ChapterId { get; set; }
    public Chapter? Chapter { get; set; }
    public Visibility Visibility { get; set; } = Visibility.Family;
    public string? SourceRelativePath { get; set; }
    /// <summary>SHA-256 of the raw .eml, so importing the same email twice opens the existing letter.</summary>
    public string? SourceSha256 { get; set; }
    public DateTime ImportedAtUtc { get; set; } = DateTime.UtcNow;
    public List<LetterMedia> Media { get; } = [];
}

public sealed class LetterMedia
{
    public Guid LetterId { get; set; }
    public Letter? Letter { get; set; }
    public Guid MediaItemId { get; set; }
    public MediaItem? MediaItem { get; set; }
    public int SortOrder { get; set; }
    public LetterMediaRole Role { get; set; }
}

public sealed class Hallmark
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    /// <summary>Hallmark type key from the journey template (e.g. "baptism").</summary>
    public required string Type { get; set; }
    public string? CustomLabel { get; set; }
    public DateOnly Date { get; set; }
    public required string Title { get; set; }
    public string? Description { get; set; }
    public bool Starred { get; set; }
    public Visibility Visibility { get; set; } = Visibility.Family;
    public Guid? ChapterId { get; set; }
    public Chapter? Chapter { get; set; }
    public Guid? LetterId { get; set; }
    public Letter? Letter { get; set; }
    public List<HallmarkMedia> Media { get; } = [];
}

public sealed class HallmarkMedia
{
    public Guid HallmarkId { get; set; }
    public Hallmark? Hallmark { get; set; }
    public Guid MediaItemId { get; set; }
    public MediaItem? MediaItem { get; set; }
    public int SortOrder { get; set; }
}

public sealed class ImportJob
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public ImportJobKind Kind { get; set; }
    public ImportJobStatus Status { get; set; }
    public double Progress { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public string? Summary { get; set; }
    public string? Error { get; set; }
    /// <summary>Opaque resume state for the job runner.</summary>
    public string? StateJson { get; set; }
}

public enum MapFileKind { City, Overview }

/// <summary>An offline map extract stored in the library's maps/ folder.</summary>
public sealed class MapFile
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public MapFileKind Kind { get; set; }
    /// <summary>Path relative to the library root, with forward slashes.</summary>
    public required string RelativePath { get; set; }
    public double MinLon { get; set; }
    public double MinLat { get; set; }
    public double MaxLon { get; set; }
    public double MaxLat { get; set; }
    public int MinZoom { get; set; }
    public int MaxZoom { get; set; }
    public long SizeBytes { get; set; }
    /// <summary>The source build it was cut from (e.g. "20261205").</summary>
    public required string SourceBuild { get; set; }
    public required string SchemaVersion { get; set; }
    public DateTime DownloadedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class Setting
{
    public required string Key { get; set; }
    public string? Value { get; set; }
}
