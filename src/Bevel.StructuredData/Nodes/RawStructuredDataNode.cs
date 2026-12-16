namespace Bevel.StructuredData;

/// <summary>
///     An escape hatch for schema.org types without a typed node. Written as <c>@type</c>, optional <c>@id</c>, then
///     <see cref="Properties"/>, then <see cref="StructuredDataNode.Extra"/>.
/// </summary>
public sealed record RawStructuredDataNode : StructuredDataNode
{
    /// <summary>schema.org type name. Empty or whitespace is a BEVEL120 error and the node is omitted.</summary>
    public required string Type { get; init; }

    /// <summary>
    ///     Properties in insertion order. Nested <see cref="StructuredDataNode"/>s and <see cref="NodeRef"/>s are written
    ///     normally (their URLs are resolved), but plain string URLs here are NOT resolved. <c>@context</c> is ignored;
    ///     <c>@id</c> and <c>@type</c> keys are a BEVEL120 error and skipped. Null values are omitted.
    /// </summary>
    public IReadOnlyDictionary<string, object?> Properties { get; init; } = new Dictionary<string, object?>();
}
