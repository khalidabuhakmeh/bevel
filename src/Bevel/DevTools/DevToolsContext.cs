namespace Bevel;

/// <summary>What a dev tools panel is asked about.</summary>
public sealed class DevToolsContext
{
    /// <summary>
    ///     The page being inspected, normalized and site-relative (no <see cref="BevelOptions.PathBase" />, query or
    ///     fragment; no trailing slash except <c>/</c>); the matched route's path when one matched. <c>null</c> for a
    ///     site-wide request.
    /// </summary>
    public string? PagePath { get; init; }

    /// <summary>The Bevel route <see cref="PagePath" /> matched, or <c>null</c> when it is not a Bevel route.</summary>
    public DevToolsRouteSummary? Route { get; init; }

    /// <summary>
    ///     The item the matched route renders (a collection mapping's item), or <c>null</c>. Available in process only:
    ///     Bevel never serializes it, renders it or passes it to the sanitizer. A panel must copy out the few plain values
    ///     it wants to show.
    /// </summary>
    public object? Item { get; init; }

    /// <summary>The scoped service provider of this dev tools request.</summary>
    public required IServiceProvider Services { get; init; }

    /// <summary>The host environment name (for example <c>Development</c>).</summary>
    public string EnvironmentName { get; init; } = "";
}

/// <summary>Summary of a Bevel route. It never carries the route's item.</summary>
/// <param name="Path">Route path, for example <c>/posts/hello</c>.</param>
/// <param name="IsPage">True for Razor page routes.</param>
/// <param name="ContentType">Content type of the route, when known.</param>
/// <param name="IsExported">False when the mapping is excluded from export.</param>
/// <param name="PageType">Short name of the page component type, or null for handler routes.</param>
/// <param name="ItemType">Short name of the item type of collection mappings, else null.</param>
public sealed record DevToolsRouteSummary(
    string Path,
    bool IsPage,
    string? ContentType,
    bool IsExported,
    string? PageType,
    string? ItemType);
