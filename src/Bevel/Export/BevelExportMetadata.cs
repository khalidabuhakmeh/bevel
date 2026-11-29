namespace Bevel;

/// <summary>How an endpoint participates in static export.</summary>
public enum BevelExportBehavior
{
    /// <summary>Skip this route when exporting (it is still served live).</summary>
    Exclude,

    /// <summary>Export this route even though it requires authorization on the live app.</summary>
    AllowProtected
}

/// <summary>Endpoint metadata read by the exporter. Add it with <see cref="BevelExportConventions" />.</summary>
public sealed record BevelExportMetadata(BevelExportBehavior Behavior);

/// <summary>
///     Scoped state set by the exporter on every scope it creates: marks the scope as an export run and carries the
///     already-expanded route set per mapping so <c>ISiteLinks</c> can validate links without blocking on async item
///     delegates.
/// </summary>
internal sealed class BevelExportState
{
    public bool Active { get; private set; }

    public IReadOnlyDictionary<BevelEndpointRegistration, HashSet<string>>? KnownRoutes { get; private set; }

    /// <summary>Registrations excluded from export, computed once per export; null falls back to a live lookup.</summary>
    public IReadOnlySet<BevelEndpointRegistration>? Excluded { get; private set; }

    public void Activate(IReadOnlyDictionary<BevelEndpointRegistration, HashSet<string>> knownRoutes,
        IReadOnlySet<BevelEndpointRegistration>? excluded = null)
    {
        Active = true;
        KnownRoutes = knownRoutes;
        Excluded = excluded;
    }

    public bool IsExcluded(BevelEndpointRegistration registration)
    {
        return Excluded?.Contains(registration) ?? registration.IsExcludedFromExport;
    }
}
