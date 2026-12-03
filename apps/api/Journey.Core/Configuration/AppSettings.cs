namespace Journey.Core.Configuration;

/// <summary>App-level settings persisted in app-data (not in any library).</summary>
public sealed record AppSettings
{
    public string? LastLibraryPath { get; init; }
    public IReadOnlyList<string> KnownLibraries { get; init; } = [];
}
