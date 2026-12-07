using Bevel.Markdown.Internal;
using Xunit;

namespace Bevel.Markdown.Tests;

public class MarkdownComponentApiTests
{
    [Fact]
    public void RenderedMarkdown_with_round_trips_segments()
    {
        var seg = new MarkdownSegment(Component: "Note", Parameters: [new("Kind", "tip")], Line: 3);
        var r = new RenderedMarkdown("<p>x</p>", []);
        Assert.Null(r.Segments);
        var r2 = r with { Segments = [new MarkdownSegment("<p>x</p>"), seg] };
        Assert.Equal(2, r2.Segments!.Count);
        Assert.Equal("Note", r2.Segments[1].Component);
        Assert.Equal("tip", r2.Segments[1].Parameters![0].Value);
        Assert.Equal("<p>x</p>", r2.Html);
    }

    [Fact]
    public void Attribute_validates_name()
    {
        Assert.Null(new MarkdownComponentAttribute().Name);
        Assert.Equal("Note2", new MarkdownComponentAttribute("Note2").Name);
        Assert.Throws<ArgumentException>(() => new MarkdownComponentAttribute("note"));
        Assert.Throws<ArgumentException>(() => new MarkdownComponentAttribute("A-B"));
    }

    [Fact]
    public void Options_defaults()
    {
        var o = new BevelMarkdownOptions();
        Assert.Empty(o.ComponentAssemblies);
        Assert.True(o.ScanEntryAssembly);
        Assert.Equal(MarkdownComponentTags.Auto, o.ComponentTags);
    }

    [Fact]
    public void Format_with_source_and_without()
    {
        Assert.StartsWith("Data/x.md(42,1): error BEVELMD003: m", Diagnostics.Format(Diagnostics.UnknownComponent, "m", "Data/x.md", 42));
        var s = Diagnostics.Format(Diagnostics.MalformedComponentTag, "m", null, 7);
        Assert.StartsWith("error BEVELMD004: m (line 7 of the Markdown body) Help: ", s);
        Assert.StartsWith("error BEVELMD001: m Help: ", Diagnostics.Format("BEVELMD001", "m"));
    }
}
