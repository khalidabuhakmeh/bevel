namespace Bevel.StructuredData;

/// <summary>
///     The per-render collection of page nodes. <c>&lt;StructuredDataScope&gt;</c> creates one per render and cascades it, so
///     nothing is shared between pages or requests. Nodes are kept in registration order.
/// </summary>
public sealed class StructuredDataGraph
{
    private readonly List<StructuredDataNode> _nodes = [];
    private int _renderers;

    /// <summary>Raised only when a node was actually added.</summary>
    public event Action? Changed;

    /// <summary>The page nodes registered so far, in registration order (site nodes are added at render time).</summary>
    public IReadOnlyList<StructuredDataNode> Nodes => _nodes;

    /// <summary>
    ///     Registers <paramref name="node"/>. A <c>null</c> node, or the very same instance added twice, is ignored and does not
    ///     raise <see cref="Changed"/>.
    /// </summary>
    public void Add(StructuredDataNode node)
    {
        if (node is null) return;
        foreach (var n in _nodes)
            if (ReferenceEquals(n, node)) return;
        _nodes.Add(node);
        Changed?.Invoke();
    }

    /// <summary>Counts <c>&lt;StructuredData /&gt;</c> instances attached to this graph; returns the new count.</summary>
    internal int AttachRenderer() => Interlocked.Increment(ref _renderers);

    internal void DetachRenderer() => Interlocked.Decrement(ref _renderers);
}
