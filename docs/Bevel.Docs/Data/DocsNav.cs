namespace Bevel.Docs.Data;

/// <summary>A page in the sidebar.</summary>
public sealed record NavLink(string Title, string Url, string? Since = null, string? Label = null, string? LabelTone = null);

/// <summary>A sidebar entry: a plain page (no children) or a sub-folder group (landing link plus children).</summary>
/// <summary>A sidebar entry. <see cref="Expanded" /> (folder front matter <c>expanded: true</c>) keeps the children visible from anywhere in the section; otherwise they show only while the reader is inside the folder.</summary>
public sealed record NavItem(string Title, string Url, IReadOnlyList<NavLink> Children, string? Since = null, bool Expanded = false, string? Label = null, string? LabelTone = null);

/// <summary>A top-level section (a folder under <c>Data/Docs</c>).</summary>
public sealed record NavSection(
    string Slug,
    string Title,
    string Description,
    string Url,
    IReadOnlyList<NavItem> Items);

/// <summary>Site navigation: sections in order. Exposed as <c>ISiteData.Nav</c>.</summary>
public sealed record DocsNav(IReadOnlyList<NavSection> Sections);

[DependsOn("Docs")]
public sealed class DocsNavLoader : IBevelDataLoader<DocsNav>
{
    public string Name => "Nav";

    public Task<DocsNav> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(DocsNavigation.BuildTree(context.Get<IReadOnlyList<DocPage>>("Docs")));
}
