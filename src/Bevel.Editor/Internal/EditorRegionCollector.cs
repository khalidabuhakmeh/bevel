namespace Bevel.Editor.Internal;

/// <summary>
///     Per-request collector of <see cref="Editable{TModel}" /> regions. Inactive by default; enabled by
///     <see cref="EditorMiddleware" /> only on eligible loopback Development HTML requests.
/// </summary>
internal sealed class EditorRegionCollector(EditorProvenanceStore provenance)
{
    private readonly List<EditorRegionDto> _regions = [];

    /// <summary>True only when the active HTTP request is eligible for edit-mode markers and script injection.</summary>
    public bool Enabled { get; private set; }

    /// <summary>Regions recorded during the current request.</summary>
    public IReadOnlyList<EditorRegionDto> Regions => _regions;

    /// <summary>Turns on marker emission for the current request.</summary>
    public void Enable() => Enabled = true;

    /// <summary>
    ///     Resolves provenance for an <see cref="Editable{TModel}" /> instance and registers it with a sequential id.
    ///     Returns <see langword="null" /> if nothing resolvable was supplied.
    /// </summary>
    public int? Register(object? model, Type declaredModelType, string? explicitFile, string? label)
    {
        if (!Enabled) return null;

        var resolved = provenance.Resolve(model, declaredModelType, explicitFile, label);
        if (resolved is null) return null;

        var id = _regions.Count + 1;
        _regions.Add(resolved with { Id = id });
        return id;
    }
}
