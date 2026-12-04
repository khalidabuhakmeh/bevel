using System.Collections;

namespace Bevel.Images;

/// <summary>
///     Ordered image rules. Rules apply in the order they were added, and for each property the last matching rule that
///     sets it wins.
/// </summary>
public sealed class BevelImageRuleCollection : IEnumerable<BevelImageRuleEntry>
{
    private readonly List<BevelImageRuleEntry> _entries = [];

    /// <summary>Number of rules.</summary>
    public int Count => _entries.Count;

    /// <summary>
    ///     Adds a rule. <paramref name="glob" /> matches the site-relative URL path, for example <c>/posts/**/x.png</c>
    ///     (case-insensitive, <c>/</c> separators). A bad glob is reported as BEVEL130 at startup.
    /// </summary>
    public BevelImageRuleCollection Add(string glob, Action<BevelImageRule> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var rule = new BevelImageRule();
        configure(rule);
        _entries.Add(new BevelImageRuleEntry(glob, rule));
        return this;
    }

    /// <inheritdoc />
    public IEnumerator<BevelImageRuleEntry> GetEnumerator() => _entries.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
