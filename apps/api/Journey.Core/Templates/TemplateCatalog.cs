using System.Text.Json;
using Journey.Core.Configuration;

namespace Journey.Core.Templates;

/// <summary>Loads the journey templates embedded from the repo's <c>templates/</c> folder.</summary>
public sealed class TemplateCatalog
{
    private readonly Dictionary<string, JourneyTemplate> _templates;

    public TemplateCatalog()
    {
        var assembly = typeof(TemplateCatalog).Assembly;
        _templates = assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith("templates/", StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal))
            .Select(n =>
            {
                using var stream = assembly.GetManifestResourceStream(n)!;
                return JsonSerializer.Deserialize<JourneyTemplate>(stream, JsonDefaults.Options)
                    ?? throw new InvalidOperationException($"Template {n} is empty.");
            })
            .ToDictionary(t => t.Key, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyCollection<JourneyTemplate> All => _templates.Values;

    public JourneyTemplate? Find(string key) => _templates.GetValueOrDefault(key);
}
