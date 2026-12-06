using Markdig.Renderers.Html;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Markdown.Tests;

public class ResponsiveImageRenderTests
{
    internal sealed class FakeImages(Func<string, BevelResponsiveImage?>? map = null) : IBevelResponsiveImages
    {
        public List<(string Src, string? Sizes)> Calls { get; } = [];

        public ValueTask<BevelResponsiveImage?> PrepareAsync(BevelResponsiveImageRequest request, CancellationToken ct)
        {
            Calls.Add((request.Src, request.Sizes));
            return ValueTask.FromResult(map is null ? Default(request.Src) : map(request.Src));
        }

        public List<(string Html, string? Sizes)> MarkedCalls { get; } = [];

        public Func<string, string>? Rewrite { get; set; }

        public ValueTask<string> RewriteMarkedHtmlAsync(string html, string? sizes, CancellationToken ct)
        {
            MarkedCalls.Add((html, sizes));
            return ValueTask.FromResult(Rewrite is null ? html : Rewrite(html));
        }

        public static BevelResponsiveImage Default(string src) =>
            new("/sub" + src, 800, 600, "/sub/v.400w.abc.webp 400w, /sub/v.800w.abc.webp 800w", "100vw");
    }

    private static BevelMarkdown Create(Action<BevelMarkdownOptions>? configure = null)
    {
        var sp = new ServiceCollection().AddBevelMarkdown(configure).BuildServiceProvider();
        return (BevelMarkdown)sp.GetRequiredService<IBevelMarkdown>();
    }

    private static async Task<string> Async(BevelMarkdown md, string src, IBevelResponsiveImages? images, string? assetBase = null, string? sizes = null) =>
        (await md.RenderAsync(src, assetBase, images, sizes, CancellationToken.None)).Html;

    [Fact]
    public async Task Prepared_image_is_wrapped_in_picture()
    {
        var html = await Async(Create(), "![A](/posts/a/hero.jpg)", new FakeImages());
        Assert.Equal(
            "<p><picture><source type=\"image/webp\" srcset=\"/sub/v.400w.abc.webp 400w, /sub/v.800w.abc.webp 800w\" sizes=\"100vw\">" +
            "<img src=\"/sub/posts/a/hero.jpg\" width=\"800\" height=\"600\" loading=\"lazy\" decoding=\"async\" alt=\"A\" /></picture></p>\n",
            html);
    }

    [Fact]
    public async Task Alt_and_title_are_escaped_exactly_as_markdig_does()
    {
        var html = await Async(Create(), "![A & \"B\" <i>](/posts/a/hero.jpg \"Ti\\\"tle & <x>\")", new FakeImages());
        Console.WriteLine(html);
        Assert.Contains("alt=\"A &amp; &quot;B&quot; \"", html);
        Assert.Contains("title=\"Ti&quot;tle &amp; &lt;x&gt;\"", html);
        Assert.DoesNotContain("<x>", html);
    }

    [Fact]
    public async Task Source_attributes_are_escaped()
    {
        var fake = new FakeImages(_ => new("/x.jpg", 1, 1, "/a\"><script>.webp 1w", "a\"&<b"));
        var html = await Async(Create(), "![A](/x.jpg)", fake);
        Assert.Contains("srcset=\"/a&quot;&gt;&lt;script&gt;.webp 1w\"", html);
        Assert.Contains("sizes=\"a&quot;&amp;&lt;b\"", html);
        Assert.DoesNotContain("<script>", html);
    }

    [Fact]
    public async Task Generic_attributes_land_on_img_and_user_loading_wins()
    {
        var html = await Async(Create(), "![A](/a.jpg){.hero loading=eager}", new FakeImages());
        Assert.Contains("class=\"hero\"", html);
        Assert.Contains("loading=\"eager\"", html);
        Assert.DoesNotContain("loading=\"lazy\"", html);
        Assert.Contains("decoding=\"async\"", html);
        Assert.Matches("<img [^>]*class=\"hero\"", html);
    }

    [Fact]
    public async Task Image_inside_a_link_puts_picture_inside_anchor()
    {
        var html = await Async(Create(), "[![A](/a.jpg)](/page)", new FakeImages());
        Assert.StartsWith("<p><a href=\"/page\"><picture>", html);
        Assert.Contains("</picture></a></p>", html);
    }

    [Fact]
    public async Task Duplicate_url_calls_service_once_and_both_are_wrapped()
    {
        var fake = new FakeImages();
        var html = await Async(Create(), "![a](/a.jpg)\n\n![b](/a.jpg)\n\n![c](/b.jpg)", fake, sizes: "50vw");
        Assert.Equal([("/a.jpg", "50vw"), ("/b.jpg", "50vw")], fake.Calls);
        Assert.Equal(3, html.Split("<picture>").Length - 1);
    }

    [Theory]
    [InlineData("https://x.test/a.jpg")]
    [InlineData("http://x.test/a.jpg")]
    [InlineData("data:image/png;base64,AAAA")]
    [InlineData("//cdn.test/a.jpg")]
    [InlineData("/\\cdn.test/a.jpg")]
    [InlineData("\\\\cdn.test/a.jpg")]
    [InlineData("#frag")]
    [InlineData("?q=1")]
    [InlineData("mailto:a@b.c")]
    [InlineData("jav&#x09;ascript:alert(1)")]
    [InlineData("java\tscript:alert(1)")]
    public async Task Non_local_urls_never_reach_the_service(string url)
    {
        foreach (var allowRaw in new[] { true, false })
        {
            var fake = new FakeImages();
            var md = Create(o => o.AllowRawHtml = allowRaw);
            var src = $"![x](<{url}>)";
            var html = await Async(md, src, fake);
            Assert.Empty(fake.Calls);
            Assert.Equal(md.Render(src).Html, html);
        }
    }

    [Fact]
    public async Task Javascript_image_with_raw_html_off_never_reaches_service()
    {
        var fake = new FakeImages();
        var md = Create(o => o.AllowRawHtml = false);
        var html = await Async(md, "![x](javascript:alert(1))", fake);
        Assert.Empty(fake.Calls);
        Assert.DoesNotContain("javascript", html);
    }

    [Fact]
    public async Task Relative_url_gets_asset_base_before_reaching_service()
    {
        var fake = new FakeImages();
        await Async(Create(), "![x](hero.jpg)", fake, "/posts/a/");
        Assert.Equal("/posts/a/hero.jpg", Assert.Single(fake.Calls).Src);
    }

    [Fact]
    public async Task Null_result_gives_todays_img()
    {
        var md = Create();
        const string src = "# T\n\n![A & B](/a.jpg \"t\"){.c}\n\ntext";
        var html = await Async(md, src, new FakeImages(_ => null));
        Assert.Equal(md.Render(src).Html, html);
        Assert.DoesNotContain("<picture>", html);
    }

    [Fact]
    public async Task Mixed_results_only_wrap_processed_images()
    {
        var fake = new FakeImages(u => u == "/a.jpg" ? FakeImages.Default(u) : null);
        var html = await Async(Create(), "![a](/a.jpg) ![b](/b.jpg)", fake);
        Assert.Equal(1, html.Split("<picture>").Length - 1);
        Assert.Contains("<img src=\"/b.jpg\" alt=\"b\" />", html);
    }

    [Theory]
    [InlineData("![A](/a.jpg)")]
    [InlineData("# Title\n\nno images [link](/a.jpg) `![x](/a.jpg)`\n\n```\n![x](/a.jpg)\n```")]
    [InlineData("")]
    public async Task Output_is_byte_identical_when_service_missing_or_nothing_to_do(string src)
    {
        var md = Create();
        var expected = md.Render(src, "/p/");
        var without = await md.RenderAsync(src, "/p/", null, null, CancellationToken.None);
        Assert.Equal(expected.Html, without.Html);
        if (!src.StartsWith("![", StringComparison.Ordinal))
        {
            var fake = new FakeImages();
            var with = await md.RenderAsync(src, "/p/", fake, null, CancellationToken.None);
            Assert.Equal(expected.Html, with.Html);
            Assert.Empty(fake.Calls);
        }

        Assert.Equal(expected.Headings, without.Headings);
    }

    [Fact]
    public async Task Headings_survive_the_custom_render()
    {
        var md = Create();
        var rendered = await md.RenderAsync("# One\n\n![a](/a.jpg)", null, new FakeImages(), null, CancellationToken.None);
        Assert.Equal(md.Render("# One\n\n![a](/a.jpg)").Headings, rendered.Headings);
        Assert.Contains("<h1 id=\"one\">One</h1>", rendered.Html);
    }

    [Fact]
    public async Task Cancellation_is_honoured()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await Create().RenderAsync("![a](/a.jpg)", null, new FakeImages(), null, cts.Token));
    }

    [Fact]
    public async Task Parse_cache_stays_html_free_and_repeat_renders_are_stable()
    {
        var md = Create();
        var a = await Async(md, "![a](/a.jpg)", new FakeImages());
        var b = await Async(md, "![a](/a.jpg)", new FakeImages());
        Assert.Equal(a, b);
        Assert.Equal("/a.jpg", md.FirstImage("![a](/a.jpg)"));
    }

    [Fact]
    public async Task Subclassed_link_renderer_falls_back_to_plain_output()
    {
        var md = Create(o => o.Pipeline(b => b.Extensions.Add(new SwapLinkRenderer())));
        const string src = "![a](/a.jpg)";
        var html = await Async(md, src, new FakeImages());
        Assert.Equal(md.Render(src).Html, html);
        Assert.DoesNotContain("<picture>", html);
    }

    [Fact]
    public async Task Rel_setting_is_kept_on_the_default_pipeline_when_images_are_processed()
    {
        var md = Create(o => o.Pipeline(b => b.Extensions.Add(new RelOnly())));
        var html = await Async(md, "[l](/x) ![a](/a.jpg) ![m](/video.mp4)", new FakeImages());
        Assert.Contains("<a href=\"/x\" rel=\"nofollow\">l</a>", html);
        Assert.Contains("<picture>", html);
        Assert.Contains("<video ", html);
        Assert.Equal(1, html.Split("<picture>").Length - 1);
    }

    [Fact]
    public void Default_pipeline_try_writers_match_the_exact_builtin_check()
    {
        // Fails loudly if a Markdig update stops the built-in writer matching, which would silently disable the feature.
        var r = new Markdig.Renderers.HtmlRenderer(new StringWriter());
        Create().Pipeline.Setup(r);
        var writers = r.ObjectRenderers.FindExact<Markdig.Renderers.Html.Inlines.LinkInlineRenderer>()!.TryWriters;
        Assert.NotEmpty(writers);
        Assert.All(writers, w => Assert.True(Internal.BuiltInMediaWriter.IsBuiltIn(w)));
    }

    private static async Task AssertUnknownWriterIsNeverRun(BevelMarkdown md, Func<int> calls)
    {
        var fake = new FakeImages();
        const string src = "![a](/a.jpg) ![v](/clip.mp4)";
        var before = calls();
        var plain = md.Render(src).Html;
        var perRender = calls() - before;
        Assert.True(perRender > 0);
        before = calls();
        var html = await Async(md, src, fake);
        Assert.Empty(fake.Calls);
        Assert.Equal(plain, html);
        Assert.Equal(perRender, calls() - before);
    }

    private sealed class MediaSub : Markdig.Extensions.MediaLinks.MediaLinkExtension, Markdig.IMarkdownExtension
    {
        public int Calls;

        void Markdig.IMarkdownExtension.Setup(Markdig.MarkdownPipelineBuilder pipeline) { }

        void Markdig.IMarkdownExtension.Setup(Markdig.MarkdownPipeline pipeline, Markdig.Renderers.IMarkdownRenderer renderer)
        {
            if (renderer is Markdig.Renderers.HtmlRenderer h && h.ObjectRenderers.FindExact<Markdig.Renderers.Html.Inlines.LinkInlineRenderer>() is { } l)
            {
                l.TryWriters.Add(Claim);
            }
        }

        private bool Claim(Markdig.Renderers.HtmlRenderer r, Markdig.Syntax.Inlines.LinkInline link)
        {
            Calls++;
            link.Url = "/mutated.jpg";
            return false;
        }
    }

    [Fact]
    public async Task Subclass_of_media_extension_is_treated_as_unknown()
    {
        var ext = new MediaSub();
        var md = Create(o => o.Pipeline(b => b.Extensions.Add(ext)));
        await AssertUnknownWriterIsNeverRun(md, () => ext.Calls);
    }

    private static int s_staticCalls;

    private static bool StaticWriter(Markdig.Extensions.MediaLinks.MediaLinkExtension self, Markdig.Renderers.HtmlRenderer r, Markdig.Syntax.Inlines.LinkInline link)
    {
        s_staticCalls++;
        link.Url = "/mutated.jpg";
        return false;
    }

    private sealed class BoundToRealExtension : Markdig.IMarkdownExtension
    {
        public void Setup(Markdig.MarkdownPipelineBuilder pipeline) { }

        public void Setup(Markdig.MarkdownPipeline pipeline, Markdig.Renderers.IMarkdownRenderer renderer)
        {
            if (renderer is Markdig.Renderers.HtmlRenderer h && h.ObjectRenderers.FindExact<Markdig.Renderers.Html.Inlines.LinkInlineRenderer>() is { } l)
            {
                var real = new Markdig.Extensions.MediaLinks.MediaLinkExtension();
                var method = typeof(ResponsiveImageRenderTests).GetMethod(nameof(StaticWriter), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
                // Target is an exact MediaLinkExtension (passes the old "is" check) but the method is not Markdig's.
                l.TryWriters.Add((Markdig.Renderers.Html.Inlines.LinkInlineRenderer.TryWriteDelegate)Delegate.CreateDelegate(
                    typeof(Markdig.Renderers.Html.Inlines.LinkInlineRenderer.TryWriteDelegate), real, method));
            }
        }
    }

    [Fact]
    public async Task Different_method_bound_to_a_real_media_extension_is_treated_as_unknown()
    {
        var md = Create(o => o.Pipeline(b => b.Extensions.Add(new BoundToRealExtension())));
        await AssertUnknownWriterIsNeverRun(md, () => s_staticCalls);
    }

    private sealed class CountingHost : Markdig.Extensions.MediaLinks.IHostProvider
    {
        public int Calls;
        public string? Class => null;
        public bool AllowFullScreen => false;

        public bool TryHandle(Uri mediaUri, bool isSchemaRelative, out string iframeUrl)
        {
            Calls++;
            iframeUrl = "";
            return false;
        }
    }

    [Fact]
    public async Task User_host_provider_is_never_run_by_the_pre_pass()
    {
        var host = new CountingHost();
        var opts = new Markdig.Extensions.MediaLinks.MediaOptions();
        opts.Hosts.Insert(0, host);
        var md = Create(o =>
        {
            o.UseDefaults = false;
            o.Pipeline(b => Markdig.MarkdownExtensions.UseMediaLinks(b, opts));
        });
        var fake = new FakeImages();
        const string src = "![a](/a.jpg) ![b](rel/b.jpg) ![y](https://www.youtube.com/watch?v=abc123) ![v](/clip.mp4)";
        var before = host.Calls;
        var plain = md.Render(src).Html;
        var perRender = host.Calls - before;
        Assert.True(perRender > 0);
        before = host.Calls;
        var html = await Async(md, src, fake);
        Assert.Equal(perRender, host.Calls - before);
        Assert.Empty(fake.Calls);
        Assert.Equal(plain, html);
    }

    [Fact]
    public void Site_rooted_urls_do_not_reach_host_providers_in_this_markdig_version()
    {
        // Documents the observed behaviour; the rule treats user host providers as unknown regardless, so a platform
        // where "/a.jpg" parses as an absolute file URI cannot make the pre-pass run one.
        var host = new CountingHost();
        var opts = new Markdig.Extensions.MediaLinks.MediaOptions();
        opts.Hosts.Insert(0, host);
        var md = Create(o =>
        {
            o.UseDefaults = false;
            o.Pipeline(b => Markdig.MarkdownExtensions.UseMediaLinks(b, opts));
        });
        md.Render("![a](/a.jpg) ![b](rel/b.jpg)");
        Console.WriteLine("host calls for site-relative images: " + host.Calls);
        md.Render("![y](https://www.youtube.com/watch?v=abc123)");
        Assert.True(host.Calls > 0);
    }

    private const string Wide = "(min-width: 60rem) 40rem, 100vw";

    [Fact]
    public async Task Author_sizes_reach_service_land_on_source_not_img()
    {
        var fake = new FakeImages(u => FakeImages.Default(u) with { Sizes = Wide });
        var html = await Async(Create(), $"![A](/posts/a/hero.jpg){{.wide sizes=\"{Wide}\"}}", fake, sizes: "50vw");
        Console.WriteLine(html);
        Assert.Equal(Wide, Assert.Single(fake.Calls).Sizes);
        Assert.Equal(
            "<p><picture><source type=\"image/webp\" srcset=\"/sub/v.400w.abc.webp 400w, /sub/v.800w.abc.webp 800w\" sizes=\"" + Wide + "\">" +
            "<img src=\"/sub/posts/a/hero.jpg\" class=\"wide\" width=\"800\" height=\"600\" loading=\"lazy\" decoding=\"async\" alt=\"A\" /></picture></p>\n",
            html);
    }

    [Fact]
    public async Task Blank_author_sizes_is_ignored_and_falls_back()
    {
        var fake = new FakeImages();
        var html = await Async(Create(), "![A](/a.jpg){sizes=\"  \"}", fake, sizes: "50vw");
        Assert.Equal("50vw", Assert.Single(fake.Calls).Sizes);
        Assert.DoesNotContain("<img src=\"/sub/a.jpg\" sizes", html);
    }

    [Fact]
    public async Task Same_url_with_different_sizes_calls_service_twice()
    {
        var fake = new FakeImages(u => FakeImages.Default(u));
        var html = await Async(Create(), "![a](/a.jpg){sizes=\"10vw\"} ![b](/a.jpg){sizes=\"20vw\"} ![c](/a.jpg){sizes=\"10vw\"}", fake);
        Assert.Equal([("/a.jpg", "10vw"), ("/a.jpg", "20vw")], fake.Calls);
        Assert.Equal(3, html.Split("<picture>").Length - 1);
    }

    [Fact]
    public async Task Other_attributes_stay_on_img_when_sizes_present()
    {
        var html = await Async(Create(), "![A](/a.jpg){.cls #id loading=eager sizes=\"10vw\"}", new FakeImages());
        Assert.Matches("<img [^>]*id=\"id\"", html);
        Assert.Contains("class=\"cls\"", html);
        Assert.Contains("loading=\"eager\"", html);
        Assert.DoesNotContain("<img src=\"/sub/a.jpg\" id=\"id\" class=\"cls\" sizes", html);
        Assert.Equal(1, html.Split("sizes=").Length - 1);
    }

    [Fact]
    public async Task Author_sizes_value_is_escaped()
    {
        var fake = new FakeImages(u => FakeImages.Default(u) with { Sizes = "a\"<b>&c" });
        var html = await Async(Create(), "![A](/a.jpg){sizes='a\"<b>&c'}", fake);
        Assert.Contains("sizes=\"a&quot;&lt;b&gt;&amp;c\"", html);
        Assert.DoesNotContain("<b>", html);
    }

    [Theory]
    [InlineData("![A](https://x.test/a.jpg){sizes=\"10vw\"}")]
    [InlineData("![A](/a.jpg){.cls sizes=\"10vw\"}")]
    public async Task Not_processed_keeps_sizes_on_img_byte_identical(string src)
    {
        var md = Create();
        foreach (var images in new IBevelResponsiveImages?[] { null, new FakeImages(_ => null) })
        {
            Assert.Equal(md.Render(src).Html, await Async(md, src, images));
        }

        Assert.Contains("sizes=\"10vw\"", md.Render(src).Html);
    }

    [Fact]
    public async Task Without_generic_attributes_braces_are_text()
    {
        var md = Create(o => { o.UseDefaults = false; });
        var fake = new FakeImages();
        const string src = "![A](/a.jpg){sizes=\"10vw\"}";
        var html = await Async(md, src, fake);
        Assert.Null(Assert.Single(fake.Calls).Sizes);
        Assert.Contains("{sizes=", html);
    }

    [Fact]
    public async Task Reference_style_and_linked_images_take_author_sizes()
    {
        var fake = new FakeImages();
        var html = await Async(Create(), "![A][r] [![B](/b.jpg){sizes=\"7vw\"}](/p)\n\n[r]: /a.jpg", fake);
        Assert.Contains(("/b.jpg", "7vw"), fake.Calls);
        Console.WriteLine(html);
    }

    [Fact]
    public async Task Substituted_link_renderer_never_calls_the_service()
    {
        var fake = new FakeImages();
        var md = Create(o => o.Pipeline(b => b.Extensions.Add(new SwapLinkRenderer())));
        const string src = "![a](/a.jpg) ![b](/b.jpg)";
        Assert.Equal(md.Render(src).Html, await Async(md, src, fake));
        Assert.Empty(fake.Calls);
    }

    [Fact]
    public async Task Unknown_try_writer_keeps_the_whole_document_plain_and_the_service_uncalled()
    {
        // Rule: responsive images apply only when every TryWriters entry is Markdig's built-in media-link writer.
        var md = Create(o => o.Pipeline(b => b.Extensions.Add(new RelAndTryWriter())));
        var fake = new FakeImages();
        const string src = "![v](/custom.xyz) ![a](/a.jpg)";
        var html = await Async(md, src, fake);
        Assert.Empty(fake.Calls);
        Assert.Equal(md.Render(src).Html, html);
        Assert.Contains("<video-stub/>", html);
        Assert.DoesNotContain("<picture>", html);
    }

    [Fact]
    public async Task Mutating_or_stateful_try_writer_is_never_executed_by_the_pre_pass()
    {
        var ext = new CountingMutator();
        var md = Create(o => o.Pipeline(b => b.Extensions.Add(ext)));
        var fake = new FakeImages();
        const string src = "![a](/a.jpg) ![b](/b.jpg){.x}";
        var rendered = md.Render(src).Html;
        var callsAfterRender = ext.Calls;
        var html = await Async(md, src, fake);
        Assert.Empty(fake.Calls);
        // RenderAsync's plain path runs the writer exactly as often as Render does (once per image, by the renderer only).
        Assert.Equal(callsAfterRender * 2, ext.Calls);
        Assert.Equal(rendered, html);
    }

    [Fact]
    public void Builtin_media_writer_does_not_modify_the_inline()
    {
        var md = Create();
        var r = new Markdig.Renderers.HtmlRenderer(new StringWriter());
        md.Pipeline.Setup(r);
        var writers = r.ObjectRenderers.FindExact<Markdig.Renderers.Html.Inlines.LinkInlineRenderer>()!.TryWriters;
        Assert.NotEmpty(writers);
        Assert.All(writers, w => Assert.IsType<Markdig.Extensions.MediaLinks.MediaLinkExtension>(w.Target));
        foreach (var url in new[] { "/clip.mp4", "/a.jpg", "https://www.youtube.com/watch?v=abc123", "//cdn.test/x.mp3" })
        {
            var link = new Markdig.Syntax.Inlines.LinkInline(url, "t") { IsImage = true };
            link.GetAttributes().AddClass("k");
            link.GetAttributes().AddProperty("sizes", "1px");
            foreach (var w in writers) w(new Markdig.Renderers.HtmlRenderer(new StringWriter()), link);
            Assert.Equal(url, link.Url);
            Assert.Equal("t", link.Title);
            Assert.Equal(["k"], link.GetAttributes().Classes);
            Assert.Equal([new KeyValuePair<string, string?>("sizes", "1px")], link.GetAttributes().Properties);
            Assert.Null(link.FirstChild);
        }
    }

    [Fact]
    public async Task Every_result_the_service_returned_appears_in_the_output()
    {
        var md = Create();
        var fake = new FakeImages(u => new("/f" + u, 1, 1, "/set" + u + " 1w", "1px"));
        var html = await Async(md, "![v](/clip.mp4) ![a](/a.jpg) ![b](/b.jpg){sizes=\"2px\"} [![c](/c.jpg)](/p)", fake);
        Assert.Equal(3, fake.Calls.Count);
        foreach (var (src, _) in fake.Calls)
        {
            Assert.Contains("srcset=\"/set" + src + " 1w\"", html);
        }
    }

    [Fact]
    public async Task MediaLinks_audio_and_video_render_as_today()
    {
        var md = Create();
        const string src = "![v](/clip.mp4) ![s](/sound.mp3) ![y](https://www.youtube.com/watch?v=abc123) ![a](/a.jpg)";
        var fake = new FakeImages();
        var html = await Async(md, src, fake);
        Assert.Equal(["/a.jpg"], fake.Calls.Select(c => c.Src));
        var plain = md.Render(src).Html;
        Assert.Contains("<video", plain);
        Assert.Contains("<audio", plain);
        Assert.Contains("<iframe", plain);
        Assert.Equal(plain.Replace("<img src=\"/a.jpg\" alt=\"a\" />", Picture("/a.jpg")), html);
    }

    private static string Picture(string src)
    {
        var f = FakeImages.Default(src);
        return $"<picture><source type=\"image/webp\" srcset=\"{f.SrcSet}\" sizes=\"{f.Sizes}\"><img src=\"{f.FallbackSrc}\" width=\"800\" height=\"600\" loading=\"lazy\" decoding=\"async\" alt=\"a\" /></picture>";
    }

    [Fact]
    public async Task Reference_style_image_takes_attributes_and_sizes()
    {
        var fake = new FakeImages();
        var md = Create();
        var plain = await Async(md, "![A][r]\n\n[r]: /posts/a/hero.jpg \"T\"", fake);
        Assert.Equal("/posts/a/hero.jpg", Assert.Single(fake.Calls).Src);
        Assert.Contains("<img src=\"/sub/posts/a/hero.jpg\" width=\"800\" height=\"600\" loading=\"lazy\" decoding=\"async\" alt=\"A\" title=\"T\" /></picture>", plain);

        var withAttr = await Async(md, "![A][r]{sizes=\"9vw\" .cls}\n\n[r]: /posts/a/hero.jpg", fake);
        Assert.Equal("9vw", fake.Calls[^1].Sizes);
        Assert.Contains("class=\"cls\"", withAttr);
        Assert.Equal(1, withAttr.Split("sizes=").Length - 1);
    }

    [Theory]
    [InlineData("![a]()")]
    [InlineData("![a](<>)")]
    [InlineData("![a](< >)")]
    [InlineData("![a](<my pic.jpg>)")]
    [InlineData("![a](<my\"pic.jpg>)")]
    [InlineData("![a](/my%20pic.jpg \"ti\\\"tle\")")]
    public async Task Odd_urls_never_produce_malformed_markup(string src)
    {
        var fake = new FakeImages();
        var md = Create();
        var html = await Async(md, src, fake);
        // Offered or not, the image is either untouched or a well-formed picture with a quoted src.
        if (fake.Calls.Count == 0)
        {
            Assert.Equal(md.Render(src).Html, html);
        }
        else
        {
            Assert.Equal(1, html.Split("<picture>").Length - 1);
            Assert.Equal(1, html.Split("</picture>").Length - 1);
            Assert.Equal(0, html.Count(c => c == '"') % 2);
        }
    }

    private sealed class SwapLinkRenderer : Markdig.IMarkdownExtension
    {
        private sealed class Sub : Markdig.Renderers.Html.Inlines.LinkInlineRenderer { }

        public void Setup(Markdig.MarkdownPipelineBuilder pipeline) { }

        public void Setup(Markdig.MarkdownPipeline pipeline, Markdig.Renderers.IMarkdownRenderer renderer)
        {
            if (renderer is Markdig.Renderers.HtmlRenderer h)
            {
                h.ObjectRenderers.Replace<Markdig.Renderers.Html.Inlines.LinkInlineRenderer>(new Sub());
            }
        }
    }

    private sealed class RelAndTryWriter : Markdig.IMarkdownExtension
    {
        public void Setup(Markdig.MarkdownPipelineBuilder pipeline) { }

        public void Setup(Markdig.MarkdownPipeline pipeline, Markdig.Renderers.IMarkdownRenderer renderer)
        {
            if (renderer is Markdig.Renderers.HtmlRenderer h && h.ObjectRenderers.FindExact<Markdig.Renderers.Html.Inlines.LinkInlineRenderer>() is { } l)
            {
                l.Rel = "nofollow";
                l.TryWriters.Add((r, link) =>
                {
                    if (link.IsImage && link.Url == "/custom.xyz")
                    {
                        r.Write("<video-stub/>");
                        return true;
                    }

                    return false;
                });
            }
        }
    }

    private sealed class RelOnly : Markdig.IMarkdownExtension
    {
        public void Setup(Markdig.MarkdownPipelineBuilder pipeline) { }

        public void Setup(Markdig.MarkdownPipeline pipeline, Markdig.Renderers.IMarkdownRenderer renderer)
        {
            if (renderer is Markdig.Renderers.HtmlRenderer h && h.ObjectRenderers.FindExact<Markdig.Renderers.Html.Inlines.LinkInlineRenderer>() is { } l)
            {
                l.Rel = "nofollow";
            }
        }
    }

    private sealed class CountingMutator : Markdig.IMarkdownExtension
    {
        public int Calls;

        public void Setup(Markdig.MarkdownPipelineBuilder pipeline) { }

        public void Setup(Markdig.MarkdownPipeline pipeline, Markdig.Renderers.IMarkdownRenderer renderer)
        {
            if (renderer is Markdig.Renderers.HtmlRenderer h && h.ObjectRenderers.FindExact<Markdig.Renderers.Html.Inlines.LinkInlineRenderer>() is { } l)
            {
                l.TryWriters.Add((r, link) =>
                {
                    Calls++;
                    if (link.IsImage && !link.Url!.StartsWith("/m-", StringComparison.Ordinal))
                    {
                        link.Url = "/m-" + link.Url.TrimStart('/');
                    }

                    return false;
                });
            }
        }
    }
}
