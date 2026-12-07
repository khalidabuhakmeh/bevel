using Bevel.Markdown.Internal;
using Markdig;
using Markdig.Syntax;
using Xunit;

namespace Bevel.Markdown.Tests;

public class ComponentParserTests
{
    private static MarkdownPipeline Pipeline(bool allowHtml, Func<string, bool>? registered = null)
    {
        // Same order as BevelMarkdownOptions.BuildPipeline: extension added, then DisableHtml.
        var b = new MarkdownPipelineBuilder().UseAdvancedExtensions();
        b.Extensions.Add(new ComponentExtension(registered));
        if (!allowHtml) b.DisableHtml();
        return b.Build();
    }

    private static (MarkdownDocument Doc, string Html) Run(string md, bool allowHtml = true, Func<string, bool>? registered = null)
    {
        var p = Pipeline(allowHtml, registered);
        var doc = Markdig.Markdown.Parse(md, p);
        return (doc, doc.ToHtml(p));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Recognized_at_top_level(bool allowHtml)
    {
        var (doc, html) = Run("Hello\n\n<Note Kind=\"tip\" Text=\"a &amp; b\" />\n\nBye", allowHtml);
        var seg = Assert.Single(ComponentExtension.ComponentsOf(doc)!);
        Assert.Equal("Note", seg.Component);
        Assert.Equal(3, seg.Line);
        Assert.Equal("Kind", seg.Parameters![0].Name);
        Assert.Equal("a & b", seg.Parameters[1].Value);
        Assert.Contains($"<!--bevelmd:{ComponentExtension.NonceOf(doc)}:0-->", html);
        Assert.DoesNotContain("<Note", html);
        Assert.Empty(ComponentExtension.ProblemsOf(doc));
    }

    [Theory]
    [InlineData("- item\n  ::: box\n  <Note />\n  :::")]
    [InlineData("- item\n\n  ::: box\n  <Note />\n  :::")]
    [InlineData("> ::: box\n> <Note />\n> :::")]
    [InlineData("1. item\n   ::: box\n   <Note />\n   :::")]
    public void Container_inside_list_or_quote_is_not_recognized(string md)
    {
        foreach (var allow in new[] { true, false })
        {
            var (doc, html) = Run(md, allow);
            Assert.Null(ComponentExtension.ComponentsOf(doc));
            Assert.DoesNotContain("bevelmd:", html);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Container_inside_container_at_top_level_is_recognized(bool allow)
    {
        var (doc, _) = Run("::: outer\n::: inner\n<Note />\n:::\n:::", allow);
        Assert.Equal("Note", Assert.Single(ComponentExtension.ComponentsOf(doc)!).Component);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tag_after_a_closed_list_holding_a_container_is_recognized(bool allow)
    {
        var (doc, _) = Run("- item\n  ::: box\n  text\n  :::\n\n<Note />\n", allow);
        Assert.Equal("Note", Assert.Single(ComponentExtension.ComponentsOf(doc)!).Component);
    }

    [Theory]
    [InlineData("```\n<Note />\n```")]
    [InlineData("text <Note /> inline")]
    [InlineData("    <Note />")]
    [InlineData("> <Note />")]
    [InlineData("- <Note />")]
    [InlineData("1. <Note />")]
    [InlineData("<note />")]
    [InlineData("`<Note />`")]
    public void Not_recognized(string md)
    {
        foreach (var allow in new[] { true, false })
        {
            var (doc, html) = Run(md, allow);
            Assert.Null(ComponentExtension.ComponentsOf(doc));
            Assert.DoesNotContain("bevelmd:", html);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Recognized_inside_custom_containers_including_nested(bool allowHtml)
    {
        var (doc, html) = Run("::: tabs\n### One\n<Note A=\"1\" />\n\n::: inner\n<Note A=\"2\" />\n:::\n:::\n", allowHtml);
        var segs = ComponentExtension.ComponentsOf(doc)!;
        Assert.Equal(["1", "2"], segs.Select(x => x.Parameters![0].Value));
        Assert.Equal([3, 6], segs.Select(x => x.Line));
        Assert.Contains("bevelmd:", html);
        Assert.DoesNotContain("<Note", html);
    }

    [Theory]
    [InlineData("::: tabs\n    <Note />\n:::")]
    [InlineData("::: tabs\n> <Note />\n:::")]
    [InlineData("::: tabs\n- <Note />\n:::")]
    [InlineData("> [!NOTE]\n> <Note />")]
    [InlineData("- item\n\n  <Note />")]
    [InlineData("- a\n  - b\n\n  <Note />")]
    public void Not_recognized_inside_containers_when_quoted_listed_or_code_indented(string md)
    {
        foreach (var allow in new[] { true, false })
            Assert.Null(ComponentExtension.ComponentsOf(Run(md, allow).Doc));
    }

    [Theory]
    [InlineData("- one\n- two\n\n<Note />\n")]
    [InlineData("1. one\n2. two\n\n<Note />\n")]
    [InlineData("> quote\n\n<Note />\n")]
    [InlineData("- a\n  - b\n\n<Note />\n")]
    [InlineData("::: box\ntext\n:::\n<Note />\n")]
    [InlineData("::: box\ntext\n:::\n\n<Note />\n")]
    [InlineData("::: box\n- one\n\n<Note />\n:::\n")]
    [InlineData("::: box\n> quote\n\n<Note />\n:::\n")]
    public void Recognized_after_a_closed_list_quote_or_container(string md)
    {
        foreach (var allow in new[] { true, false })
        {
            var (doc, html) = Run(md, allow);
            Assert.Single(ComponentExtension.ComponentsOf(doc)!);
            Assert.DoesNotContain("<Note", html);
        }
    }

    [Theory]
    [InlineData("- one\n<Note />\n")]
    [InlineData("> quote\n<Note />\n")]
    [InlineData("::: box\n- one\n<Note />\n:::\n")]
    public void Not_recognized_when_it_is_a_lazy_continuation_of_a_list_or_quote(string md)
    {
        foreach (var allow in new[] { true, false })
            Assert.Null(ComponentExtension.ComponentsOf(Run(md, allow).Doc));
    }

    [Fact]
    public void Paragraph_followed_by_tag_is_not_interrupted()
    {
        var (doc, html) = Run("some text\n<Note />");
        Assert.Null(ComponentExtension.ComponentsOf(doc));
        Assert.Contains("<Note />", html);
    }

    [Fact]
    public void Unregistered_open_close_pair_stays_html()
    {
        var (doc, html) = Run("<Foo>bar</Foo>\n", registered: _ => false);
        Assert.Null(ComponentExtension.ComponentsOf(doc));
        Assert.Empty(ComponentExtension.ProblemsOf(doc));
        Assert.Contains("<Foo>bar</Foo>", html);
    }

    [Fact]
    public void Deferred_mode_open_close_pair_stays_html()
    {
        var (doc, html) = Run("<Foo>bar</Foo>\n");
        Assert.Empty(ComponentExtension.ProblemsOf(doc));
        Assert.Contains("<Foo>bar</Foo>", html);
    }

    [Fact]
    public void Registered_unclosed_tag_is_malformed_problem_not_exception()
    {
        var (doc, html) = Run("a\n\n<Note Kind=\"x\"\n  Text=\"y\" />\n", registered: n => n == "Note");
        var p = Assert.Single(ComponentExtension.ProblemsOf(doc));
        Assert.Equal(Diagnostics.MalformedComponentTag, p.Id);
        Assert.Equal(3, p.Line);
        Assert.DoesNotContain("bevelmd:", html);
    }

    [Fact]
    public void Unregistered_self_closing_is_still_a_component_for_the_binder()
    {
        var (doc, _) = Run("<Ghost />", registered: _ => false);
        Assert.Equal("Ghost", Assert.Single(ComponentExtension.ComponentsOf(doc)!).Component);
    }

    [Fact]
    public void Unreadable_attributes_record_problem()
    {
        var (doc, _) = Run("<Note Kind='tip' />");
        var p = Assert.Single(ComponentExtension.ProblemsOf(doc));
        Assert.Equal(Diagnostics.BadComponentParameter, p.Id);
        Assert.Equal(1, p.Line);
    }

    [Fact]
    public void Fake_marker_survives_as_comment()
    {
        var (doc, html) = Run("<!--bevelmd:abc:0-->\n\n<Note />");
        Assert.Contains("<!--bevelmd:abc:0-->", html);
        Assert.Single(ComponentExtension.ComponentsOf(doc)!);
        Assert.NotEqual("abc", ComponentExtension.NonceOf(doc));
    }

    [Fact]
    public void Plain_text_walker_skips_block()
    {
        var (doc, _) = Run("Before\n\n<Note />\n\nAfter");
        Assert.Equal("Before After", PlainTextWalker.Text(doc));
    }

    [Fact]
    public void Very_long_line_is_not_a_component()
    {
        var (doc, _) = Run("<Note A=\"" + new string('x', 9000) + "\" />");
        Assert.Null(ComponentExtension.ComponentsOf(doc));
    }
}
