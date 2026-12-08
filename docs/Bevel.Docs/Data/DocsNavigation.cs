namespace Bevel.Docs.Data;

/// <summary>Pure navigation logic: ordering, the sidebar tree and the linear previous/next sequence.</summary>
public static class DocsNavigation
{
    private static readonly StringComparer Cmp = StringComparer.OrdinalIgnoreCase;

    /// <summary>Sections ordered by their <c>_index.md</c> <c>order</c>, then title.</summary>
    public static IReadOnlyList<(DocPage Landing, IReadOnlyList<DocPage> Pages)> Sections(IEnumerable<DocPage> pages)
    {
        var all = pages.ToList();
        return all.Where(static p => p.Kind == DocKind.Section)
            .OrderBy(static p => p.Order).ThenBy(static p => p.Title, Cmp)
            .Select(landing => (landing,
                (IReadOnlyList<DocPage>)all.Where(p =>
                    Cmp.Equals(p.Section, landing.Section) && p.Kind is DocKind.Page or DocKind.Folder && p.Nav).ToList()))
            .ToList();
    }

    /// <summary>
    ///     Entries of one section in display order: top-level pages and sub-folder groups sorted together by
    ///     (order, title); a group takes the order and title of its <c>_index.md</c>. Children sort the same way.
    /// </summary>
    public static IReadOnlyList<(DocPage Entry, IReadOnlyList<DocPage> Children)> Entries(
        IReadOnlyList<DocPage> sectionPages)
    {
        var top = sectionPages.Where(static p => p.Folder.Length == 0 && p.Kind == DocKind.Page)
            .Select(p => (Entry: p, Children: (IReadOnlyList<DocPage>)[]));
        var groups = sectionPages.Where(static p => p.Kind == DocKind.Folder)
            .Select(g => (Entry: g, Children: (IReadOnlyList<DocPage>)sectionPages
                .Where(p => p.Kind == DocKind.Page && Cmp.Equals(p.Folder, g.Folder))
                .OrderBy(static p => p.Order).ThenBy(static p => p.Title, Cmp).ToList()));
        return top.Concat(groups).OrderBy(static e => e.Entry.Order).ThenBy(static e => e.Entry.Title, Cmp).ToList();
    }

    /// <summary>
    ///     The linear reading order: for each section in order, each entry (a group contributes its landing page, then
    ///     its children). Home and section landings are not part of it.
    /// </summary>
    public static IReadOnlyList<DocPage> Sequence(IEnumerable<DocPage> pages)
    {
        var all = pages.ToList();
        var result = new List<DocPage>();
        foreach (var (_, sectionPages) in Sections(all))
        foreach (var (entry, children) in Entries(sectionPages))
        {
            result.Add(entry);
            result.AddRange(children);
        }

        return result;
    }

    public static DocsNav BuildTree(IReadOnlyList<DocPage> pages) => new(
        Sections(pages).Select(s => new NavSection(s.Landing.Section, s.Landing.Title, s.Landing.Description,
                s.Landing.Url,
                Entries(s.Pages).Select(e => new NavItem(e.Entry.Title, e.Entry.Url,
                    e.Children.Select(static c => new NavLink(c.Title, c.Url, c.Since, c.Label, c.LabelTone)).ToList(), e.Entry.Since, e.Entry.Expanded, e.Entry.Label, e.Entry.LabelTone))
                .ToList()))
            .ToList());
}
