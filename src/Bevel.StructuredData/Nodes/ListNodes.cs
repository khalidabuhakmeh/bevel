// Property names mirror schema.org properties; per-property XML docs are omitted on purpose.
#pragma warning disable CS1591

namespace Bevel.StructuredData;

/// <summary>schema.org <c>CollectionPage</c>.</summary>
public sealed record CollectionPageNode : StructuredDataNode
{
    public required string Name { get; init; }
    public string? Description { get; init; }
    public string? Url { get; init; }
    public ItemListNode? MainEntity { get; init; }
}

/// <summary>schema.org <c>ItemList</c>. <c>numberOfItems</c> and each item's <c>position</c> (1-based) are written for you.</summary>
public sealed record ItemListNode : StructuredDataNode
{
    public string? Name { get; init; }
    public IReadOnlyList<ListItemNode> Items { get; init; } = [];
}

/// <summary>schema.org <c>ListItem</c>. <c>position</c> is assigned by the enclosing <see cref="ItemListNode"/>.</summary>
public sealed record ListItemNode : StructuredDataNode
{
    public string? Name { get; init; }
    public string? Url { get; init; }
    public StructuredDataNode? Item { get; init; }
}
