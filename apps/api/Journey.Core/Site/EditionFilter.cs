using Journey.Core.Domain;

namespace Journey.Core.Site;

/// <summary>Which audience a site is built for.</summary>
public enum Edition { Family, Public }

/// <summary>
/// The one place that decides what followers may see (ARCHITECTURE.md §9). Both the in-app
/// preview and the exporter go through it, so the privacy rules can't drift apart.
/// </summary>
public sealed class EditionFilter(Edition edition)
{
    public Edition Edition { get; } = edition;

    /// <summary>Public edition: Public only. Family edition: Public and Family. Private: never.</summary>
    public bool Allows(Visibility visibility) =>
        Edition == Edition.Family ? visibility != Visibility.Private : visibility == Visibility.Public;

    /// <summary>Hidden media are never shown, whatever their visibility.</summary>
    public bool Shows(MediaItem media) => !media.Hidden && Allows(media.Visibility);

    /// <summary>The name to print, or null when this person asked not to be named in public.</summary>
    public string? NameOf(Person person) =>
        Edition == Edition.Public && person.HideNameInPublic ? null : person.DisplayName;
}
