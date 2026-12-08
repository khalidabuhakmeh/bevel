using Bevel.Docs.Data;

namespace Bevel.Docs.Tests;

public sealed class NavigationTests
{
    [Fact]
    public void Derives_section_slug_and_urls()
    {
        var pages = Pages.Build(Pages.Sample());
        Assert.Equal("/", pages.Single(p => p.Kind == DocKind.Home).Url);
        Assert.Equal("/a/", pages.Single(p => p.SourcePath == "a/_index.md").Url);
        Assert.Equal("/a/zeta/", pages.Single(p => p.SourcePath == "a/zeta.md").Url);
        Assert.Equal("/b/tour/", pages.Single(p => p.SourcePath == "b/tour/_index.md").Url);
        Assert.Equal("/b/tour/one/", pages.Single(p => p.SourcePath == "b/tour/one.md").Url);
        Assert.Equal("B", pages.Single(p => p.SourcePath == "b/only.md").SectionTitle);
    }

    [Fact]
    public void Sections_order_by_index_order_and_pages_by_order_then_title()
    {
        var pages = Pages.Build(Pages.Sample());
        var tree = DocsNavigation.BuildTree(pages);
        Assert.Equal(["b", "a"], tree.Sections.Select(s => s.Slug));
        Assert.Equal(["First", "Alpha", "Zeta"], tree.Sections[1].Items.Select(i => i.Title));
        Assert.Equal(["Only", "Tour"], tree.Sections[0].Items.Select(i => i.Title));
        Assert.Equal(["One", "Two"], tree.Sections[0].Items[1].Children.Select(c => c.Title));
    }

    [Fact]
    public void Prev_next_run_across_section_boundaries()
    {
        var pages = Pages.Build(Pages.Sample());
        DocPage Get(string path) => pages.Single(p => p.SourcePath == path);

        Assert.Null(Get("b/only.md").Prev);
        Assert.Equal("Tour", Get("b/only.md").Next!.Title);
        Assert.Equal("One", Get("b/tour/two.md").Prev!.Title);
        // Last page of section b links to the first page of section a, and back.
        Assert.Equal("/a/first/", Get("b/tour/two.md").Next!.Url);
        Assert.Equal("/b/tour/two/", Get("a/first.md").Prev!.Url);
        Assert.Null(Get("a/zeta.md").Next);
        // Landings and home are outside the reading order.
        Assert.Null(Get("a/_index.md").Prev);
        Assert.Null(Get("index.md").Next);
    }

    [Fact]
    public void Hidden_page_is_out_of_the_tree_and_prev_next_but_neighbors_link_across_it()
    {
        var items = Pages.Sample();
        items.Add(Pages.Make("a/moved.md", "Moved", 1) with { Nav = false });
        var pages = Pages.Build(items);
        DocPage Get(string path) => pages.Single(p => p.SourcePath == path);

        var tree = DocsNavigation.BuildTree(pages);
        Assert.DoesNotContain(tree.Sections.SelectMany(s => s.Items), i => i.Title == "Moved");
        Assert.DoesNotContain(DocsNavigation.Sequence(pages), p => p.Title == "Moved");
        Assert.Equal("Alpha", Get("a/first.md").Next!.Title);
        Assert.Equal("/a/zeta/", Get("a/alpha.md").Next!.Url);
        Assert.Equal("/a/moved/", Get("a/moved.md").Url);
    }

    [Fact]
    public void Edit_url_points_at_the_source_file()
    {
        var pages = Pages.Build(Pages.Sample(), editBase: "https://example.test/edit/main");
        Assert.Equal("https://example.test/edit/main/docs/Bevel.Docs/Data/Docs/b/tour/one.md",
            pages.Single(p => p.SourcePath == "b/tour/one.md").EditUrl);
        var defaults = Pages.Build(Pages.Sample());
        Assert.StartsWith(DocsBuild.DefaultRepoEditBase + "docs/Bevel.Docs/Data/Docs/", defaults[0].EditUrl);
    }

    [Fact]
    public void Duplicate_url_is_an_error_naming_the_file()
    {
        var d = new CollectingDiagnostics();
        // Same URL via different casing.
        Pages.Build([.. Pages.Sample(), Pages.Make("a/Zeta.md", "Other")], d);
        var error = Assert.Single(d.Items, i => i.Code == "DOCS005");
        Assert.True(error.IsError);
        Assert.Equal("Data/Docs/a/Zeta.md", error.File);
    }

    [Fact]
    public void Section_without_index_is_an_error()
    {
        var d = new CollectingDiagnostics();
        Pages.Build([Pages.Make("c/page.md", "Page")], d);
        Assert.Contains(d.Items, i => i.Code == "DOCS006" && i.IsError);
    }

    [Fact]
    public void Description_over_160_warns_with_file()
    {
        var d = new CollectingDiagnostics();
        Pages.Build([.. Pages.Sample(), Pages.Make("a/long.md", "Long", description: new string('x', 161))], d);
        var warning = Assert.Single(d.Items, i => i.Code == "DOCS001");
        Assert.False(warning.IsError);
        Assert.Equal("Data/Docs/a/long.md", warning.File);

        var ok = new CollectingDiagnostics();
        Pages.Build([.. Pages.Sample(), Pages.Make("a/ok.md", "Ok", description: new string('x', 160))], ok);
        Assert.DoesNotContain(ok.Items, i => i.Code == "DOCS001");
    }

    [Fact]
    public void Label_and_tone_flow_to_page_and_nav_items()
    {
        var pages = Pages.Sample();
        pages[7] = pages[7] with { Label = " Tutorial ", LabelTone = "Accent" };
        pages[8] = pages[8] with { Label = "New" };
        var built = Pages.Build(pages);
        var tour = built.Single(p => p.SourcePath == "b/tour/_index.md");
        Assert.Equal(("Tutorial", "accent"), (tour.Label, tour.LabelTone));
        var item = DocsNavigation.BuildTree(built).Sections[0].Items[1];
        Assert.Equal(("Tutorial", "accent"), (item.Label, item.LabelTone));
        Assert.Equal(("New", "neutral"), (item.Children[0].Label, item.Children[0].LabelTone));
    }

    [Fact]
    public void Unknown_label_tone_fails_with_DOCS034()
    {
        var d = new CollectingDiagnostics();
        var pages = Pages.Sample();
        pages[2] = pages[2] with { Label = "Hot", LabelTone = "purple" };
        Pages.Build(pages, d);
        var e = Assert.Single(d.Items, i => i.Code == "DOCS034");
        Assert.True(e.IsError);
        Assert.Contains("neutral, accent, new, caution, ink", e.Message);
        Assert.Contains("a/zeta.md", e.File);
    }

    [Fact]
    public void Overlong_label_fails_with_DOCS035()
    {
        var d = new CollectingDiagnostics();
        var pages = Pages.Sample();
        pages[2] = pages[2] with { Label = new string('x', 17) };
        Pages.Build(pages, d);
        Assert.Contains(d.Items, i => i.Code == "DOCS035" && i.IsError);
    }
}
