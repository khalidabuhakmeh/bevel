namespace Bevel.Docs.Data;

/// <summary>A component parameter as written in Markdown (typed at render time by the registry).</summary>
public sealed record ComponentParam(string Name, string Value);

/// <summary>
///     A slice of a page body: either rendered HTML (<see cref="Html" />) or an allow-listed component
///     (<see cref="Component" /> + <see cref="Params" />).
/// </summary>
public sealed record PageSegment(
    string? Html = null,
    string? Component = null,
    IReadOnlyList<ComponentParam>? Params = null);
