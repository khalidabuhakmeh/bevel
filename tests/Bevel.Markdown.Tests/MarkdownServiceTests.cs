using Bevel.Markdown;
using Markdig;
using Bevel.Markdown.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Markdown.Tests;

public class MarkdownServiceTests
{
    private static BevelMarkdown Create(Action<BevelMarkdownOptions>? configure = null)
    {
        var sp = new ServiceCollection().AddBevelMarkdown(configure).BuildServiceProvider();
        return (BevelMarkdown)sp.GetRequiredService<IBevelMarkdown>();
    }

    [Fact]
    public void Options_have_documented_defaults()
    {
        var o = new BevelMarkdownOptions();
        Assert.True(o.UseDefaults);
        Assert.True(o.AllowRawHtml);
        Assert.Equal(200, o.WordsPerMinute);
        Assert.Equal("<!--more-->", o.ExcerptMarker);
        Assert.Null(o.ExcerptMaxLength);
        Assert.Throws<ArgumentOutOfRangeException>(() => o.WordsPerMinute = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => o.ExcerptMaxLength = 0);
    }

    [Fact]
    public void Registration_is_idempotent_and_applies_every_configure()
    {
        var services = new ServiceCollection();
        services.AddBevelMarkdown(o => o.WordsPerMinute = 100).AddBevelMarkdown(o => o.ExcerptMaxLength = 7);
        Assert.Single(services, d => d.ServiceType == typeof(IBevelMarkdown));
        Assert.Single(services, d => d.ServiceType == typeof(BevelMarkdownMarker));
        var md = services.BuildServiceProvider().GetRequiredService<IBevelMarkdown>();
        Assert.Equal(2, md.ReadingMinutes(101));
        Assert.Equal("one two…", md.Excerpt("one two three"));
    }

    [Fact]
    public void Default_headings_use_github_ids()
        => Assert.Contains("id=\"hello-world\"", Create().Render("## Hello World").Html);

    [Fact]
    public void Pipeline_customization_takes_effect()
    {
        Assert.Contains("<br", Create(o => o.Pipeline(b => b.UseSoftlineBreakAsHardlineBreak())).Render("a\nb").Html);
        Assert.DoesNotContain("<br", Create().Render("a\nb").Html);
    }

    [Fact]
    public void UseDefaults_false_drops_auto_ids()
        => Assert.DoesNotContain("id=", Create(o => o.UseDefaults = false).Render("## Hi").Html);

    [Fact]
    public void AllowRawHtml_false_escapes_html_and_true_passes_it()
    {
        Assert.Contains("<div>x</div>", Create().Render("<div>x</div>").Html);
        var html = Create(o => o.AllowRawHtml = false).Render("<div>x</div>").Html;
        Assert.DoesNotContain("<div>", html);
        Assert.Contains("&lt;div&gt;", html);
    }

    [Fact]
    public void Heading_ids_match_rendered_html_including_duplicates()
    {
        var md = Create();
        const string src = "# Intro\n\n## Intro\n\n> ### Intro *there*\n\n- ## `Code` heading";
        var r = md.Render(src);
        Assert.Equal(["intro", "intro-1", "intro-there", "code-heading"], r.Headings.Select(h => h.Id));
        Assert.Equal(["intro", "intro-1", "intro-there", "code-heading"], md.Headings(src).Select(h => h.Id));
        foreach (var h in r.Headings)
        {
            Assert.Contains($"id=\"{h.Id}\"", r.Html);
        }

        Assert.Equal("Intro there", md.Headings(src)[2].Text);
        Assert.Equal(3, md.Headings(src)[2].Level);
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("", 0)]
    [InlineData("one two  three", 3)]
    [InlineData("# Title\n\nSome **bold** and `code` words", 6)]
    [InlineData("[link text](http://x) ![alt text](a.png)", 2)]
    [InlineData("<div>skip</div>\n\nkept", 1)]
    [InlineData("```\nlet a = 1\n```", 4)]
    public void WordCount(string? src, int expected) => Assert.Equal(expected, Create().WordCount(src!));

    [Fact]
    public void ReadingMinutes_rounds_up_with_minimum_one()
    {
        var md = Create();
        Assert.Equal(1, md.ReadingMinutes(""));
        Assert.Equal(1, md.ReadingMinutes(200));
        Assert.Equal(2, md.ReadingMinutes(201));
        Assert.Equal(1, md.ReadingMinutes(string.Join(' ', Enumerable.Repeat("w", 200))));
        Assert.Equal(2, md.ReadingMinutes(string.Join(' ', Enumerable.Repeat("w", 201))));
    }

    [Fact]
    public void PlainText_collapses_and_drops_html_and_alt()
    {
        var t = Create().PlainText("# Hi *there*\n\nline one\nline two <b>x</b> ![alt](i.png) [a link](u)\n\n- item\n- item2\n\n<div>no</div>");
        Assert.Equal("Hi there line one line two x a link item item2", t);
        Assert.Equal("", Create().PlainText(null!));
    }

    [Fact]
    public void Excerpt_uses_marker_when_present()
    {
        var src = "First para.\n\nSecond para.\n\n<!--more-->\n\nAfter.";
        Assert.Equal("First para. Second para.", Create().Excerpt(src));
    }

    [Fact]
    public void Excerpt_marker_inside_code_fence_is_ignored()
    {
        var src = "First para.\n\n```\n<!--more-->\n```\n\nThird.";
        Assert.Equal("First para.", Create().Excerpt(src));
    }

    [Fact]
    public void Excerpt_falls_back_to_first_paragraph_and_handles_empty()
    {
        var md = Create();
        Assert.Equal("Hello world", md.Excerpt("# T\n\nHello *world*\n\nNext"));
        Assert.Equal("", md.Excerpt(""));
        Assert.Equal("", md.Excerpt(null!));
    }

    [Fact]
    public void Excerpt_marker_works_when_raw_html_disabled()
        => Assert.Equal("A b.", Create(o => o.AllowRawHtml = false).Excerpt("A b.\n\n<!--more-->\n\nrest"));

    [Fact]
    public void Excerpt_custom_marker()
        => Assert.Equal("Alpha.", Create(o => o.ExcerptMarker = "<!--cut-->").Excerpt("Alpha.\n\n<!--cut-->\n\nB."));

    [Fact]
    public void Excerpt_truncation_edges()
    {
        var md = Create();
        Assert.Equal("one two", md.Excerpt("one two", 7));            // exactly the limit
        Assert.Equal("one…", md.Excerpt("one two", 6));               // one over: cut on word boundary
        Assert.Equal("one two…", md.Excerpt("one two three", 8));     // boundary right after a word
        Assert.Equal("Super…", md.Excerpt("Supercalifragilistic", 5)); // single long word: hard cut
        Assert.Throws<ArgumentOutOfRangeException>(() => md.Excerpt("x", 0));
    }

    [Fact]
    public void Excerpt_uses_configured_max_length_and_argument_overrides()
    {
        var md = Create(o => o.ExcerptMaxLength = 3);
        Assert.Equal("one…", md.Excerpt("one two three"));
        Assert.Equal("one two three", md.Excerpt("one two three", 100));
    }

    [Theory]
    [InlineData("no image here", null)]
    [InlineData("![a](img/x.png) ![b](y.png)", "img/x.png")]
    [InlineData("[link](l.html) ![b](https://cdn/y.png)", "https://cdn/y.png")]
    public void FirstImage(string src, string? expected) => Assert.Equal(expected, Create().FirstImage(src));

    [Fact]
    public void Render_rewrites_relative_urls_on_ast()
    {
        var html = Create().Render("![i](a.png) [l](/abs) [m](https://x/y) [h](#f) [d](sub/p.png?x=1#y)", "/assets/").Html;
        Assert.Contains("src=\"/assets/a.png\"", html);
        Assert.Contains("href=\"/abs\"", html);
        Assert.Contains("href=\"https://x/y\"", html);
        Assert.Contains("href=\"#f\"", html);
        Assert.Contains("href=\"/assets/sub/p.png?x=1#y\"", html);
    }

    [Fact]
    public void Render_does_not_use_or_corrupt_cache()
    {
        var md = Create();
        var src = new string("![i](a.png)".AsSpan());
        md.FirstImage(src);
        Assert.Equal(1, md.Cache.Count);
        md.Render(src, "/b");
        Assert.Equal(1, md.Cache.Hits + md.Cache.Misses);
        Assert.Equal("a.png", md.FirstImage(src));
    }

    [Fact]
    public void Cache_hits_same_instance_and_bounds_capacity()
    {
        var md = Create();
        var a = new string("alpha text".AsSpan());
        md.WordCount(a);
        md.Headings(a);
        md.Excerpt(a);
        Assert.Equal(1, md.Cache.Misses);
        Assert.Equal(2, md.Cache.Hits);

        for (var i = 0; i < 20; i++)
        {
            md.WordCount("post " + i + new string('x', i));
        }

        Assert.Equal(8, md.Cache.Count);
        var before = md.Cache.Misses;
        md.WordCount(a); // evicted
        Assert.Equal(before + 1, md.Cache.Misses);
    }

    [Theory]
    [InlineData("img.png", true)]
    [InlineData("./img.png", true)]
    [InlineData("/abs.png", false)]
    [InlineData("//cdn/x.png", false)]
    [InlineData("https://x/y.png", false)]
    [InlineData("mailto:a@b", false)]
    [InlineData("data:image/png;base64,AA", false)]
    [InlineData("#frag", false)]
    [InlineData("", false)]
    public void IsRelative(string url, bool expected) => Assert.Equal(expected, AssetBaseRewriter.IsRelative(url));

    private static string Safe(string md) => Create(o => o.AllowRawHtml = false).Render(md).Html;

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("JaVaScRiPt:alert(1)")]
    [InlineData("vbscript:msgbox(1)")]
    [InlineData("data:text/html;base64,AAAA")]
    [InlineData("  javascript:alert(1)")]
    [InlineData("&#x6A;avascript:alert(1)")]
    [InlineData("java&Tab;script:alert(1)")]
    [InlineData("java&NewLine;script:alert(1)")]
    [InlineData("&#1;javascript:alert(1)")]
    public void Unsafe_link_urls_are_neutralized_when_raw_html_off(string url)
    {
        var html = Safe($"[x](<{url}>)");
        Assert.Contains("href=\"#\"", html);
        Assert.DoesNotContain("script:", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("data:", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unsafe_autolinks_and_images_are_neutralized()
    {
        Assert.DoesNotContain("javascript", Safe("<javascript:alert(1)>"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("src=\"#\"", Safe("![a](javascript:alert(1))"));
        Assert.Contains("src=\"#\"", Safe("![a](data:image/svg+xml;base64,AAAA)"));
        Assert.Contains("src=\"#\"", Safe("![a](data:text/html;base64,AAAA)"));
        Assert.DoesNotContain("javascript", Safe("[a][r]\n\n[r]: javascript:alert(1)"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Data_image_allowed_for_images_only()
    {
        Assert.Contains("src=\"data:image/png;base64,AAAA\"", Safe("![a](data:image/png;base64,AAAA)"));
        Assert.Contains("href=\"#\"", Safe("[a](data:image/png;base64,AAAA)"));
    }

    [Fact]
    public void Safe_urls_unaffected_when_raw_html_off()
    {
        var html = Safe("[a](https://x/y) [b](http://x) [c](mailto:a@b) [d](rel/page.md) [e](#f) [g](/abs)");
        foreach (var u in new[] { "https://x/y", "http://x", "mailto:a@b", "rel/page.md", "#f", "/abs" })
        {
            Assert.Contains($"href=\"{u}\"", html);
        }
    }

    [Fact]
    public void Unsafe_urls_untouched_when_raw_html_on()
    {
        Assert.Contains("href=\"javascript:alert(1)\"", Create().Render("[x](javascript:alert(1))").Html);
        Assert.Equal("javascript:alert(1)", Create().FirstImage("![a](javascript:alert(1))"));
    }

    [Fact]
    public void Asset_base_cannot_resurrect_unsafe_url()
    {
        var html = Create(o => o.AllowRawHtml = false).Render("[x](javascript:alert(1))", "/b").Html;
        Assert.Contains("href=\"#\"", html);
    }

    [Fact]
    public void FirstImage_skips_unsafe_when_raw_html_off()
    {
        var md = Create(o => o.AllowRawHtml = false);
        Assert.Equal("ok.png", md.FirstImage("![a](javascript:x) ![b](java\tscript:x) ![c](ok.png)"));
        Assert.Null(md.FirstImage("![a](javascript:x)"));
    }
}
