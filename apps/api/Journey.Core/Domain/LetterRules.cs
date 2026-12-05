using System.Text.RegularExpressions;

namespace Journey.Core.Domain;

/// <summary>Which chapter a date belongs to (letters, hallmarks, photo days).</summary>
public static class ChapterLookup
{
    /// <summary>
    /// The chapter whose dates cover <paramref name="date"/>. An open-ended chapter (no end date)
    /// covers everything after its start. When several overlap, a Transfer wins over other kinds,
    /// then the one that started most recently.
    /// </summary>
    public static Chapter? Covering(IEnumerable<Chapter> chapters, DateOnly date) =>
        chapters
            .Where(c => c.StartDate <= date && (c.EndDate is null || c.EndDate >= date))
            .OrderByDescending(c => c.Kind == ChapterKind.Transfer)
            .ThenByDescending(c => c.StartDate)
            .FirstOrDefault();
}

/// <summary>
/// Photos placed inside a letter's text are written as <c>![caption](media:&lt;id&gt;)</c>
/// (ARCHITECTURE.md §5), so the body stays plain Markdown and the id survives a library move.
/// </summary>
public static partial class MediaReferences
{
    [GeneratedRegex(@"!\[(?<alt>[^\]\r\n]*)\]\(media:(?<id>[0-9a-fA-F]{8}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{12})\)")]
    private static partial Regex Pattern();

    public static string Token(Guid id, string? caption = null) =>
        $"![{Sanitize(caption)}](media:{id:D})";

    public static IReadOnlyList<Guid> Ids(string? markdown)
    {
        if (string.IsNullOrEmpty(markdown))
        {
            return [];
        }

        return Pattern().Matches(markdown)
            .Select(m => Guid.Parse(m.Groups["id"].Value))
            .Distinct()
            .ToList();
    }

    /// <summary>Removes references to media the reader isn't allowed to see (and the blank line left behind).</summary>
    public static string KeepOnly(string markdown, IReadOnlySet<Guid> allowed) =>
        Pattern().Replace(markdown, m => allowed.Contains(Guid.Parse(m.Groups["id"].Value)) ? m.Value : "");

    /// <summary>Plain text for excerpts and reading time: no photo references, no Markdown punctuation.</summary>
    public static string PlainText(string? markdown)
    {
        if (string.IsNullOrEmpty(markdown))
        {
            return "";
        }

        var text = Pattern().Replace(markdown, "");
        text = PlainLinks().Replace(text, "${text}");
        text = Markup().Replace(text, "");
        return Whitespace().Replace(text, " ").Trim();
    }

    public static string Excerpt(string? markdown, int maxChars = 180)
    {
        var text = PlainText(markdown);
        if (text.Length <= maxChars)
        {
            return text;
        }

        var cut = text.LastIndexOf(' ', maxChars);
        return text[..(cut > maxChars / 2 ? cut : maxChars)].TrimEnd(',', '.', ';', ':', ' ') + "…";
    }

    /// <summary>About 200 words a minute; never less than one minute.</summary>
    public static int ReadMinutes(string? markdown)
    {
        var words = PlainText(markdown).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        return Math.Max(1, (int)Math.Round(words / 200.0, MidpointRounding.AwayFromZero));
    }

    private static string Sanitize(string? caption) =>
        string.IsNullOrWhiteSpace(caption) ? "" : caption.Replace('[', '(').Replace(']', ')').ReplaceLineEndings(" ").Trim();

    [GeneratedRegex(@"\[(?<text>[^\]]*)\]\([^)]*\)")]
    private static partial Regex PlainLinks();

    [GeneratedRegex(@"(^|\n)\s{0,3}(#{1,6}\s+|>\s?|[-*+]\s+|\d+\.\s+)|[*_`~]+")]
    private static partial Regex Markup();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}

/// <summary>Hallmark defaults and the privacy rule tied to hallmark types (PRODUCT_SPEC.md §8).</summary>
public static class HallmarkRules
{
    public const string CustomType = "custom";

    /// <summary>A new hallmark of this type starts starred / at this visibility (from the template).</summary>
    public static (bool Starred, Visibility Visibility) Defaults(Templates.HallmarkTypeDefinition? type) =>
        (type?.StarredByDefault ?? false, ParseVisibility(type?.DefaultVisibility) ?? Visibility.Family);

    /// <summary>
    /// Media linked to a hallmark whose type has a default visibility (Baptism → Family) are made at
    /// least that private. Never loosens: Private stays Private. The author may raise them again
    /// afterwards. Returns how many items changed.
    /// </summary>
    public static int ApplyMediaPrivacy(Templates.HallmarkTypeDefinition? type, IEnumerable<MediaItem> media)
    {
        if (ParseVisibility(type?.DefaultVisibility) is not { } floor)
        {
            return 0;
        }

        var changed = 0;
        foreach (var item in media)
        {
            if (item.Visibility < floor)
            {
                item.Visibility = floor;
                changed++;
            }
        }

        return changed;
    }

    public static string Label(Templates.HallmarkTypeDefinition? type, string? customLabel) =>
        !string.IsNullOrWhiteSpace(customLabel) ? customLabel.Trim() : type?.Label ?? "Moment";

    public static Visibility? ParseVisibility(string? value) =>
        Enum.TryParse<Visibility>(value, ignoreCase: true, out var v) ? v : null;
}
