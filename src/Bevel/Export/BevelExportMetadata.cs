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

/// <summary>Endpoint metadata marking a static route as an asset eligible for content-hash fingerprinting.</summary>
public sealed record BevelFingerprintAssetMetadata
{
    /// <summary>Marks a static route as a fingerprinted asset (rendered before Razor pages when fingerprinting is enabled).</summary>
    public BevelFingerprintAssetMetadata() : this(false) { }

    internal BevelFingerprintAssetMetadata(bool respectInclude) => RespectInclude = respectInclude;

    internal bool RespectInclude { get; }
}

/// <summary>
///     Scoped state set by the exporter on every scope it creates: marks the scope as an export run and carries the
///     already-expanded route set per mapping so <c>ISiteLinks</c> can validate links without blocking on async item
///     delegates.
/// </summary>
internal sealed class BevelExportState
{
    public bool Active { get; private set; }

    /// <summary>
    ///     Identity of the export run this scope belongs to: a small token that is the same instance for every scope of one export (render scopes
    ///     and the contributor scope), a different one for the next export. Lets scoped helpers tell runs apart.
    /// </summary>
    internal object? Run { get; private set; }

    /// <summary>Marks a scope (without activating link validation) as part of an export run.</summary>
    internal void AttachRun(object run)
    {
        Run = run;
    }

    public IReadOnlyDictionary<BevelEndpointRegistration, HashSet<string>>? KnownRoutes { get; private set; }

    /// <summary>Registrations excluded from export, computed once per export; null falls back to a live lookup.</summary>
    public IReadOnlySet<BevelEndpointRegistration>? Excluded { get; private set; }

    /// <summary>Unprefixed asset fingerprint map (<c>/css/site.css</c> → <c>/css/site.9f8e7d6c.css</c>), read-only during page rendering.</summary>
    public IReadOnlyDictionary<string, string>? Fingerprints { get; private set; }

    public void Activate(IReadOnlyDictionary<BevelEndpointRegistration, HashSet<string>> knownRoutes,
        IReadOnlySet<BevelEndpointRegistration>? excluded = null, object? run = null,
        IReadOnlyDictionary<string, string>? fingerprints = null)
    {
        Active = true;
        Run = run;
        KnownRoutes = knownRoutes;
        Excluded = excluded;
        Fingerprints = fingerprints;
    }

    public bool IsExcluded(BevelEndpointRegistration registration)
    {
        return Excluded?.Contains(registration) ?? registration.IsExcludedFromExport;
    }
}

/// <summary>
///     Process-wide (singleton) record of whether a static export is running, so code resolved from any scope can tell
///     "no export" (dev serving, tests) from "an export is running but this scope is not part of it".
/// </summary>
internal sealed class BevelExportProgress
{
    private int _running;

    /// <summary>True from the start to the end of <see cref="BevelStaticExporter.ExportAsync" />.</summary>
    public bool InProgress => Volatile.Read(ref _running) > 0;

    /// <summary>Marks an export as running until the returned value is disposed.</summary>
    public IDisposable Begin()
    {
        Interlocked.Increment(ref _running);
        return new Ender(this);
    }

    private sealed class Ender(BevelExportProgress owner) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0) Interlocked.Decrement(ref owner._running);
        }
    }
}
