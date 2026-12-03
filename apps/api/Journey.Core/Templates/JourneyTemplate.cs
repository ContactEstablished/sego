namespace Journey.Core.Templates;

/// <summary>A terminology pack (e.g. Full-time mission). Templates are data, never code.</summary>
public sealed record JourneyTemplate(
    string Key,
    string Name,
    IReadOnlyList<string> PersonTitles,
    IReadOnlyList<int> LengthMonthsOptions,
    TemplateDefaults Defaults,
    IReadOnlyDictionary<string, string> Terms,
    IReadOnlyList<PreChapter> PreChapters,
    IReadOnlyList<HallmarkTypeDefinition> HallmarkTypes);

public sealed record TemplateDefaults(int? LengthMonths, int ChapterLengthWeeks, string EntryWeekday);

public sealed record PreChapter(string Kind, string Name);

public sealed record HallmarkTypeDefinition(
    string Key,
    string Label,
    bool StarredByDefault,
    string? DefaultVisibility = null,
    bool Computed = false);
