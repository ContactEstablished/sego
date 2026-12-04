namespace Journey.Ingest.Metadata;

/// <summary>What we read from a media file's embedded metadata.</summary>
public sealed record MediaMetadata(
    DateTime? TakenAtUtc,
    int? TakenOffsetMinutes,
    DateTime? TakenAtLocal,
    double? Latitude,
    double? Longitude,
    int? Width,
    int? Height,
    string? CameraModel);
