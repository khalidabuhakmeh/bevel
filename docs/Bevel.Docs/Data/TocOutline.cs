namespace Bevel.Docs.Data;

/// <summary>An "On this page" entry: an h2 with the h3s under it, or a lone h3 that comes before any h2.</summary>
public sealed record TocEntry(DocHeading Heading, IReadOnlyList<DocHeading> Children);

/// <summary>
///     Groups the flat h2/h3 TOC into sections for "On this page". Long outlines (the changelog, for example) are
///     collapsed: CSS shows only the h2s and expands the section that holds the scroll-spy's active link.
/// </summary>
public static class TocOutline
{
    /// <summary>More entries than this and the rail collapses h3s under their h2.</summary>
    public const int CollapseThreshold = 15;

    public static IReadOnlyList<TocEntry> Group(IReadOnlyList<DocHeading> toc)
    {
        var entries = new List<TocEntry>();
        List<DocHeading>? children = null;
        foreach (var h in toc)
        {
            if (h.Level <= 2)
            {
                children = [];
                entries.Add(new TocEntry(h, children));
            }
            else if (children is null)
                entries.Add(new TocEntry(h, [])); // h3 before any h2: stays top level
            else
                children.Add(h);
        }

        return entries;
    }

    /// <summary>True when the outline is long enough to collapse and actually has h3s to hide.</summary>
    public static bool ShouldCollapse(IReadOnlyList<DocHeading> toc) =>
        toc.Count > CollapseThreshold && toc.Any(static h => h.Level >= 3) && toc.Any(static h => h.Level <= 2);
}
