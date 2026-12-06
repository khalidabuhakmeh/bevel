using System.Net;
using System.Text.RegularExpressions;
using Bevel.Images.Internal;
using Bevel.Markdown;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bevel.Images.Tests;

/// <summary>
/// End to end: real Bevel.Markdown + real Bevel.Images, real exports (and a dev host), real fixture images.
/// </summary>
public sealed class MarkdownExportIntegrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-mdx-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _log = [];

    public MarkdownExportIntegrationTests()
    {
        var posts = Path.Combine(_root, "Data", "Posts", "a");
        Directory.CreateDirectory(posts);
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
        var fixtures = Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images");
        File.Copy(Path.Combine(fixtures, "baseline.jpg"), Path.Combine(posts, "hero.jpg"));
        File.Copy(Path.Combine(fixtures, "progressive.jpg"), Path.Combine(posts, "other.jpg"));
        File.WriteAllText(Path.Combine(posts, "logo.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"4\" height=\"4\"/>");
        File.WriteAllBytes(Path.Combine(posts, "anim.gif"), AnimatedGif());
        // Age the served directories so identity listings are trusted from their timestamps (the steady state of a real site).
        foreach (var d in new[] { posts, Path.GetDirectoryName(posts)!, Path.GetDirectoryName(Path.GetDirectoryName(posts))!, Path.Combine(_root, "wwwroot") })
            Directory.SetLastWriteTimeUtc(d, DateTime.UtcNow.AddHours(-1));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private string Dist => Path.Combine(_root, "dist");
    private string WebRoot => Path.Combine(_root, "wwwroot");

    private static byte[] AnimatedGif()
    {
        var b = new List<byte>("GIF89a"u8.ToArray());
        b.AddRange([1, 0, 1, 0, 0x80, 0, 0, 0, 0, 0, 255, 255, 255]);
        b.AddRange([0x21, 0xFF, 0x0B, .. "NETSCAPE2.0"u8.ToArray(), 3, 1, 0, 0, 0]);
        for (var i = 0; i < 2; i++)
        {
            b.AddRange([0x21, 0xF9, 4, 0, 10, 0, 0, 0]);
            b.AddRange([0x2C, 0, 0, 0, 0, 1, 0, 1, 0, 0]);
            b.AddRange([2, 2, 0x44, 0x01, 0]);
        }

        b.Add(0x3B);
        return [.. b];
    }

    // ---- site definition ----

    internal sealed class PageSpec
    {
        public string Content = "";
        public string? AssetBase = "/posts/a/";
        public bool? Optimize;
        public string? ImageSizes;
        public string? BevelImageSrc;
        public bool ThrowAfter;
        public string? PoisonRel;
        public string? PoisonFile;
    }

    internal sealed class Plan
    {
        public Dictionary<string, PageSpec> Pages { get; } = new();
        public AsyncLocal<Dictionary<string, PageSpec>?> Local { get; } = new();
        public PageSpec? Get(string route) => (Local.Value ?? Pages).GetValueOrDefault(route);
    }

    /// <summary>Fails the render once the sibling image has recorded its variants (bounded wait, no timing assertion).</summary>
    private sealed class Boom : ComponentBase
    {
        [Inject] private ImageRequirementCollector Collector { get; set; } = null!;
        [Inject] private BevelExportState State { get; set; } = null!;

        protected override async Task OnInitializedAsync()
        {
            for (var i = 0; i < 1000 && Collector.Count(State.Run) == 0; i++) await Task.Delay(10);
            throw new InvalidOperationException("render failed");
        }
    }

    /// <summary>Records a conflicting entry (same path in another casing, another key) under the export run before the Markdown renders.</summary>
    private sealed class Poison : ComponentBase
    {
        [Inject] private ImageRequirementCollector Collector { get; set; } = null!;
        [Inject] private BevelExportState State { get; set; } = null!;
        [Parameter] public string Rel { get; set; } = "";
        [Parameter] public string File { get; set; } = "";

        protected override void OnInitialized() => Collector.Record(Rel, File, "poisoned-key", 0, State.Run);
    }

    private abstract class SitePage : ComponentBase
    {
        [Inject] private Plan Plan { get; set; } = null!;
        [Inject] private ISiteLinks Links { get; set; } = null!;
        protected abstract string Route { get; }

        protected override void BuildRenderTree(RenderTreeBuilder b)
        {
            var spec = Plan.Get(Route);
            if (spec is null) return;
            if (spec.PoisonRel is not null)
            {
                b.OpenComponent<Poison>(9);
                b.AddComponentParameter(10, nameof(Poison.Rel), spec.PoisonRel);
                b.AddComponentParameter(11, nameof(Poison.File), spec.PoisonFile);
                b.CloseComponent();
            }

            b.OpenComponent<MarkdownContent>(0);
            b.AddComponentParameter(1, nameof(MarkdownContent.Content), spec.Content);
            b.AddComponentParameter(2, nameof(MarkdownContent.AssetBase), spec.AssetBase is null ? null : Links.Asset(spec.AssetBase));
            b.AddComponentParameter(3, nameof(MarkdownContent.OptimizeImages), spec.Optimize);
            b.AddComponentParameter(4, nameof(MarkdownContent.ImageSizes), spec.ImageSizes);
            b.CloseComponent();
            if (spec.BevelImageSrc is not null)
            {
                b.OpenComponent<BevelImage>(5);
                b.AddComponentParameter(6, nameof(BevelImage.Src), spec.BevelImageSrc);
                b.AddComponentParameter(7, nameof(BevelImage.Alt), "component");
                b.CloseComponent();
            }

            if (spec.ThrowAfter)
            {
                b.OpenComponent<Boom>(8);
                b.CloseComponent();
            }
        }
    }

    private sealed class P1 : SitePage { protected override string Route => "/p1"; }
    private sealed class P2 : SitePage { protected override string Route => "/p2"; }
    private sealed class P3 : SitePage { protected override string Route => "/p3"; }

    private sealed class ListLogger(List<string> sink) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string c) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel l) => true;
        public void Log<TState>(LogLevel l, EventId e, TState s, Exception? x, Func<TState, Exception?, string> f)
        {
            lock (sink) sink.Add(f(s, x));
        }

        public void Dispose() { }
    }

    private WebApplication Build(Plan plan, Action<BevelOptions>? bevel = null, bool images = true,
        Action<BevelImagesOptions>? img = null, string? dist = null, string? environment = null,
        Action<IServiceCollection>? services = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root, EnvironmentName = environment });
        builder.Logging.AddProvider(new ListLogger(_log));
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = dist ?? Dist;
            o.AssetFolders.Add(new BevelAssetFolder(Path.Combine(_root, "Data", "Posts"), "/posts", "**/*.jpg", "**/*.svg", "**/*.gif", "**/*.png"));
            bevel?.Invoke(o);
        });
        builder.Services.AddSingleton(plan);
        builder.Services.AddBevelMarkdown();
        services?.Invoke(builder.Services);
        if (images) builder.Services.AddBevelImages(img);
        var app = builder.Build();
        app.MapStatic<P1>("/p1");
        app.MapStatic<P2>("/p2");
        app.MapStatic<P3>("/p3");
        return app;
    }

    private static Plan PlanOf(params (string Route, PageSpec Spec)[] pages)
    {
        var p = new Plan();
        foreach (var (r, s) in pages) p.Pages[r] = s;
        return p;
    }

    private static PageSpec Md(string content, Action<PageSpec>? tweak = null)
    {
        var s = new PageSpec { Content = content };
        tweak?.Invoke(s);
        return s;
    }

    private static Task Export(WebApplication app, string? dir = null) =>
        app.ExportStaticSiteAsync(dir, TestContext.Current.CancellationToken);

    // ---- output inspection ----

    private static string[] HtmlFiles(string dir) =>
        Directory.GetFiles(dir, "*.html", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToArray();

    private static string Page(string dir, string name)
    {
        var flat = Path.Combine(dir, name + ".html");
        return File.ReadAllText(File.Exists(flat) ? flat : Path.Combine(dir, name, "index.html"));
    }

    private static string[] Variants(string dir) =>
        Directory.Exists(dir)
            ? Directory.GetFiles(dir, "*.webp", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray()
            : [];

    private static string[] SrcsetUrls(string html) =>
        Regex.Matches(html, "srcset=\"([^\"]*)\"")
            .SelectMany(m => WebUtility.HtmlDecode(m.Groups[1].Value).Split(','))
            .Select(c => c.Trim().Split(' ')[0]).ToArray();

    /// <summary>Every srcset URL exists in <paramref name="dir"/>, every written variant is referenced, and all are in the manifest.</summary>
    private static void AssertIntegrity(string dir, string pathBase = "")
    {
        var referenced = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in HtmlFiles(dir))
            foreach (var url in SrcsetUrls(File.ReadAllText(file)))
            {
                if (pathBase.Length > 0) Assert.StartsWith(pathBase + "/", url);
                var rel = url[pathBase.Length..].TrimStart('/');
                Assert.True(File.Exists(Path.Combine(dir, rel.Replace('/', Path.DirectorySeparatorChar))), $"srcset URL '{url}' has no file in the output");
                referenced.Add(rel);
            }

        var written = Variants(dir);
        Assert.All(written, w => Assert.Contains(w, referenced)); // nothing written that no HTML references
        var manifest = File.ReadAllText(Path.Combine(dir, ".bevel-output.json"));
        Assert.All(written, w => Assert.Contains(w, manifest));
    }

    private static string Source(string html) => Regex.Match(html, "<source[^>]*>").Value;
    private static string Img(string html, string src) => Regex.Match(html, "<img src=\"" + Regex.Escape(src) + "\"[^>]*>").Value;

    // ---- tests ----

    private sealed class PreparingContributor(IBevelImages images) : IBevelExportFileContributor
    {
        public async ValueTask ContributeAsync(BevelExportContributionContext context, CancellationToken cancellationToken) =>
            await images.PrepareAsync(new BevelImageRequest("/posts/a/hero.jpg"), cancellationToken);
    }

    [Fact]
    public async Task Preparing_images_in_a_file_contributor_fails_the_export_clearly()
    {
        await using var app = Build(PlanOf(("/p1", Md("hi"))), services: s => s.AddBevelExportFileContributor<PreparingContributor>());
        var ex = await Assert.ThrowsAnyAsync<InvalidOperationException>(() => Export(app));
        Assert.Contains("file-contributor phase", ex.Message);
        Assert.Contains("while the page renders", ex.Message);
    }

    [Fact]
    public async Task Asset_folder_image_on_two_pages_shares_variants_and_bad_images_do_not_fail_the_export()
    {
        var plan = PlanOf(
            ("/p1", Md("![Hero](hero.jpg)")),
            ("/p2", Md("Again: ![Hero](hero.jpg)")),
            ("/p3", Md("![ext](https://example.com/x.png) ![x](/missing.jpg)")));
        await using var app = Build(plan);
        await Export(app);

        var p1 = Page(Dist, "p1");
        var p2 = Page(Dist, "p2");
        Assert.Contains("<picture><source type=\"image/webp\" srcset=\"/posts/a/hero.480w.", p1);
        Assert.Equal(Source(p1), Source(p2));
        Assert.Equal(2, Variants(Dist).Length); // one set, written once
        AssertIntegrity(Dist);

        var p3 = Page(Dist, "p3");
        Assert.DoesNotContain("<picture", p3);
        Assert.Contains("<img src=\"https://example.com/x.png\" alt=\"ext\" />", p3);
        Assert.Contains("<img src=\"/missing.jpg\" alt=\"x\" />", p3);
        var warn = Assert.Single(_log, m => m.Contains("BEVEL131"));
        Assert.StartsWith("warning BEVEL131:", warn);
        Assert.Contains("missing.jpg", warn);
    }

    [Fact]
    public async Task Marked_html_block_image_exports_a_picture_and_its_variants()
    {
        var plan = PlanOf(("/p1", Md("Intro\n\n<img data-bevel-image src=\"/posts/a/hero.jpg\" alt=\"\">\n")));
        await using var app = Build(plan);
        await Export(app);

        var p1 = Page(Dist, "p1");
        Assert.Contains("<picture><source type=\"image/webp\" srcset=\"/posts/a/hero.480w.", p1);
        Assert.DoesNotContain("data-bevel-image", p1);
        Assert.Equal(2, Variants(Dist).Length);
        AssertIntegrity(Dist);
    }

    [Fact]
    public async Task Marked_html_image_is_left_as_written_when_ProcessMarkedHtmlImages_is_off()
    {
        var plan = PlanOf(("/p1", Md("<img data-bevel-image src=\"/posts/a/hero.jpg\" alt=\"\">\n")));
        await using var app = Build(plan, img: o => o.ProcessMarkedHtmlImages = false);
        await Export(app);

        var p1 = Page(Dist, "p1");
        Assert.DoesNotContain("<picture", p1);
        Assert.Contains("data-bevel-image", p1);
        Assert.Empty(Variants(Dist));
    }

    [Fact]
    public async Task Exporting_into_wwwroot_twice_succeeds_and_the_second_run_encodes_nothing()
    {
        var plan = PlanOf(("/p1", Md("![Hero](hero.jpg)")), ("/p2", Md("![Other](other.jpg)")));
        await using (var first = Build(plan, dist: WebRoot))
        {
            await Export(first);
            AssertIntegrity(WebRoot);
            var encodes = first.Services.GetRequiredService<ImageVariantCache>().EncodeCount;
            Assert.True(encodes > 0);
            var before = Variants(WebRoot);

            await Export(first); // same process
            Assert.Equal(encodes, first.Services.GetRequiredService<ImageVariantCache>().EncodeCount);
            Assert.Equal(before, Variants(WebRoot));
            AssertIntegrity(WebRoot);
        }

        await using var second = Build(plan, dist: WebRoot); // like a second `--bevel-build` process
        await Export(second);
        Assert.Equal(0, second.Services.GetRequiredService<ImageVariantCache>().EncodeCount);
        AssertIntegrity(WebRoot);
    }

    [Fact]
    public async Task PathBase_prefixes_src_and_srcset_exactly_once()
    {
        var plan = PlanOf(("/p1", Md("![Hero](hero.jpg)")));
        await using var app = Build(plan, o => { o.PathBase = "/sub"; o.RewriteHtmlLinks = true; });
        await Export(app);

        var html = Page(Dist, "p1");
        Assert.Matches("<picture><source type=\"image/webp\" srcset=\"/sub/posts/a/hero\\.480w\\.[0-9a-f]{8}\\.webp 480w, /sub/posts/a/hero\\.640w\\.[0-9a-f]{8}\\.webp 640w\" sizes=\"100vw\">", html);
        Assert.Contains("<img src=\"/sub/posts/a/hero.jpg\" width=\"640\" height=\"480\" loading=\"lazy\" decoding=\"async\" alt=\"Hero\" />", html);
        Assert.DoesNotContain("/sub/sub", html);
        AssertIntegrity(Dist, "/sub");
        // Output paths carry no PathBase.
        Assert.All(Variants(Dist), v => Assert.StartsWith("posts/a/", v));
    }

    [Fact]
    public async Task FlatHtml_with_PathBase_and_link_rewriting_has_no_double_prefix()
    {
        var plan = PlanOf(("/p1", Md("![Hero](hero.jpg)")));
        await using var app = Build(plan, o => { o.PathBase = "/sub"; o.OutputStyle = BevelOutputStyle.FlatHtml; o.RewriteHtmlLinks = true; });
        await Export(app);

        Assert.True(File.Exists(Path.Combine(Dist, "p1.html")));
        var html = File.ReadAllText(Path.Combine(Dist, "p1.html"));
        Assert.DoesNotContain("/sub/sub", html);
        Assert.DoesNotContain(".webp.html", html);
        Assert.Contains("src=\"/sub/posts/a/hero.jpg\"", html);
        Assert.Equal(html, BevelHtmlLinkRewriter.Rewrite(html, "/sub"));
        AssertIntegrity(Dist, "/sub");
    }

    [Fact]
    public async Task Development_host_serves_every_srcset_url_through_the_dev_middleware()
    {
        var plan = PlanOf(("/p1", Md("![Hero](hero.jpg)")));
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root, EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Logging.AddProvider(new ListLogger(_log));
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.AssetFolders.Add(new BevelAssetFolder(Path.Combine(_root, "Data", "Posts"), "/posts", "**/*.jpg"));
        });
        builder.Services.AddSingleton(plan);
        builder.Services.AddBevelMarkdown();
        builder.Services.AddBevelImages();
        await using var app = builder.Build();
        app.MapStatic<P1>("/p1");
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        var page = await client.GetAsync("/p1", TestContext.Current.CancellationToken);
        var html = await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var urls = SrcsetUrls(html);
        Assert.Equal(2, urls.Length);
        Assert.Equal(2, app.Services.GetRequiredService<DevVariantRegistry>().Count);
        Assert.Equal(0, app.Services.GetRequiredService<ImageRequirementCollector>().TotalCount);
        foreach (var url in urls)
        {
            var r = await client.GetAsync(url, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Equal("image/webp", r.Content.Headers.ContentType?.MediaType);
            Assert.True((await r.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)).Length > 0);
        }

        var original = await client.GetAsync("/posts/a/hero.jpg", TestContext.Current.CancellationToken);
        Assert.NotEqual("image/webp", original.Content.Headers.ContentType?.MediaType);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Same_image_from_BevelImage_and_Markdown_gives_one_set_of_variants()
    {
        var plan = PlanOf(
            ("/p1", Md("![Hero](hero.jpg)")),
            ("/p2", Md("", s => s.BevelImageSrc = "/posts/a/hero.jpg")));
        await using var app = Build(plan);
        await Export(app);

        Assert.Equal(2, Variants(Dist).Length);
        Assert.Equal(SrcsetUrls(Page(Dist, "p1")).Order(), SrcsetUrls(Page(Dist, "p2")).Order());
        AssertIntegrity(Dist);
    }

    [Fact]
    public async Task Per_image_sizes_lands_on_the_source_and_not_on_the_img()
    {
        const string sizes = "(min-width: 60rem) 40rem, 100vw";
        var plan = PlanOf(("/p1", Md($"![A mountain](hero.jpg){{.wide sizes=\"{sizes}\"}}")));
        await using var app = Build(plan);
        await Export(app);

        var html = Page(Dist, "p1");
        Assert.Contains($"sizes=\"{sizes}\"", Source(html));
        var img = Img(html, "/posts/a/hero.jpg");
        Assert.NotEmpty(img);
        Assert.DoesNotContain("sizes", img);
        Assert.Contains("class=\"wide\"", img);
        AssertIntegrity(Dist);
    }

    [Fact]
    public async Task The_same_image_twice_with_different_sizes_shares_one_set_of_variants()
    {
        var plan = PlanOf(("/p1", Md("![A](hero.jpg){sizes=\"10vw\"}\n\n![B](hero.jpg){sizes=\"20vw\"}")));
        await using var app = Build(plan);
        await Export(app);

        var html = Page(Dist, "p1");
        var sources = Regex.Matches(html, "<source[^>]*>").Select(m => m.Value).ToArray();
        Assert.Equal(2, sources.Length);
        Assert.Contains("sizes=\"10vw\"", sources[0]);
        Assert.Contains("sizes=\"20vw\"", sources[1]);
        Assert.Equal(SrcsetUrls(sources[0]), SrcsetUrls(sources[1]));
        Assert.Equal(2, Variants(Dist).Length);
        AssertIntegrity(Dist);
    }

    [Theory]
    [InlineData(null, null, null, null, "100vw")] // Sizes
    [InlineData("md", null, null, null, "md")] // MarkdownSizes > Sizes
    [InlineData("md", "rule", null, null, "rule")] // rule > MarkdownSizes
    [InlineData("md", "rule", "param", null, "param")] // ImageSizes > rule
    [InlineData("md", "rule", "param", "attr", "attr")] // per-image attribute > ImageSizes
    public async Task Sizes_precedence_end_to_end(string? markdownSizes, string? ruleSizes, string? imageSizes, string? attr, string expected)
    {
        var content = attr is null ? "![A](hero.jpg)" : $"![A](hero.jpg){{sizes=\"{attr}\"}}";
        var plan = PlanOf(("/p1", Md(content, s => s.ImageSizes = imageSizes)));
        await using var app = Build(plan, img: o =>
        {
            o.MarkdownSizes = markdownSizes;
            if (ruleSizes is not null) o.Rules.Add("posts/a/**", r => r.Sizes = ruleSizes);
        });
        await Export(app);
        Assert.Contains($"sizes=\"{expected}\"", Source(Page(Dist, "p1")));
    }

    [Fact]
    public async Task ProcessMarkdownImages_false_gives_html_identical_to_a_site_without_Bevel_Images()
    {
        var plan = PlanOf(("/p1", Md("![Hero](hero.jpg) and ![Other](other.jpg)")));
        await using (var plain = Build(plan, images: false, dist: Path.Combine(_root, "dist-plain"))) await Export(plain);
        await using var off = Build(plan, img: o => o.ProcessMarkdownImages = false);
        await Export(off);

        Assert.Equal(Page(Path.Combine(_root, "dist-plain"), "p1"), Page(Dist, "p1"));
        Assert.Empty(Variants(Dist));
    }

    [Fact]
    public async Task OptimizeImages_false_gives_html_identical_to_a_site_without_Bevel_Images()
    {
        await using (var plain = Build(PlanOf(("/p1", Md("![Hero](hero.jpg)"))), images: false, dist: Path.Combine(_root, "dist-plain"))) await Export(plain);
        await using var off = Build(PlanOf(("/p1", Md("![Hero](hero.jpg)", s => s.Optimize = false))));
        await Export(off);

        Assert.Equal(Page(Path.Combine(_root, "dist-plain"), "p1"), Page(Dist, "p1"));
        Assert.Empty(Variants(Dist));
    }

    [Fact]
    public async Task A_Skip_rule_leaves_one_image_plain_while_another_on_the_page_is_processed()
    {
        var plan = PlanOf(("/p1", Md("![Hero](hero.jpg) ![Other](other.jpg)")));
        await using var app = Build(plan, img: o => o.Rules.Add("posts/a/hero.jpg", r => r.Skip = true));
        await Export(app);

        var html = Page(Dist, "p1");
        Assert.Single(Regex.Matches(html, "<picture>"));
        Assert.Contains("<img src=\"/posts/a/hero.jpg\" alt=\"Hero\" />", html);
        Assert.All(Variants(Dist), v => Assert.StartsWith("posts/a/other.", v));
        Assert.NotEmpty(Variants(Dist));
        AssertIntegrity(Dist);
    }

    [Fact]
    public async Task Linked_image_svg_and_animated_gif_next_to_a_processed_jpeg()
    {
        var plan = PlanOf(("/p1", Md("[![A](hero.jpg)](/target/)\n\n![S](logo.svg)\n\n![G](anim.gif)")));
        await using var app = Build(plan);
        await Export(app);

        var html = Page(Dist, "p1");
        Assert.Matches("<a href=\"/target/\"><picture><source [^>]*><img src=\"/posts/a/hero\\.jpg\"[^>]*></picture></a>", html);
        Assert.Contains("<img src=\"/posts/a/logo.svg\" alt=\"S\" />", html);
        Assert.Contains("<img src=\"/posts/a/anim.gif\" alt=\"G\" />", html);
        Assert.Single(Regex.Matches(html, "<picture>"));
        Assert.All(Variants(Dist), v => Assert.StartsWith("posts/a/hero.", v));
        Assert.NotEmpty(Variants(Dist));
        Assert.True(File.Exists(Path.Combine(Dist, "posts", "a", "logo.svg")));
        AssertIntegrity(Dist);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Two_exports_at_once_with_different_markdown_images_stay_isolated(int round)
    {
        var plan = new Plan();
        await using var app = Build(plan);
        Task ExportAs(string image, string dir) => Task.Run(() =>
        {
            plan.Local.Value = new Dictionary<string, PageSpec>
            {
                ["/p1"] = Md($"![I]({image})"),
                ["/p2"] = Md($"![I]({image}){{sizes=\"5vw\"}}"),
                ["/p3"] = Md(""),
            };
            return app.ExportStaticSiteAsync(Path.Combine(_root, dir), TestContext.Current.CancellationToken);
        });

        await Task.WhenAll(ExportAs("hero.jpg", $"dist-a{round}"), ExportAs("other.jpg", $"dist-b{round}"));

        foreach (var (dir, name) in new[] { ($"dist-a{round}", "hero"), ($"dist-b{round}", "other") })
        {
            var d = Path.Combine(_root, dir);
            var v = Variants(d);
            Assert.NotEmpty(v);
            Assert.All(v, x => Assert.StartsWith($"posts/a/{name}.", x));
            AssertIntegrity(d);
            Assert.Equal(v, SrcsetUrls(Page(d, "p1")).Select(u => u.TrimStart('/')).Order(StringComparer.Ordinal).ToArray());
        }

        Assert.Equal(0, app.Services.GetRequiredService<ImageRequirementCollector>().TotalCount);
    }

    [Fact]
    public async Task A_failed_render_after_a_markdown_image_does_not_leak_variants_into_the_next_export()
    {
        var plan = PlanOf(("/p1", Md("![Hero](hero.jpg)", s => s.ThrowAfter = true)));
        await using var app = Build(plan);
        await Assert.ThrowsAnyAsync<Exception>(() => Export(app));

        plan.Pages["/p1"] = Md("![Other](other.jpg)");
        await Export(app);
        var v = Variants(Dist);
        Assert.NotEmpty(v);
        Assert.All(v, x => Assert.StartsWith("posts/a/other.", x));
        AssertIntegrity(Dist);

        // And with no images at all in the next export.
        plan.Pages["/p1"] = Md("no images here", s => s.ThrowAfter = false);
        Directory.Delete(Dist, true);
        await Export(app);
        Assert.Empty(Variants(Dist));
    }

    [Fact]
    public async Task Many_query_distinct_urls_for_one_image_give_one_set_of_variants()
    {
        var content = string.Join("\n\n", Enumerable.Range(0, 40).Select(i => $"![I{i}](hero.jpg?n={i}){{sizes=\"{i}vw\"}}"));
        var plan = PlanOf(("/p1", Md(content)));
        await using var app = Build(plan);
        await Export(app);

        var html = Page(Dist, "p1");
        Assert.Equal(40, Regex.Matches(html, "<picture>").Count);
        Assert.Single(Regex.Matches(html, "srcset=\"([^\"]+)\"").Select(m => m.Groups[1].Value).Distinct());
        Assert.Equal(2, Variants(Dist).Length);
        Assert.Equal(2, app.Services.GetRequiredService<ImageVariantCache>().EncodeCount); // one set of encodes, not forty
        AssertIntegrity(Dist);
    }

    [Fact]
    public async Task A_conflicting_markdown_image_does_not_fail_the_export_or_leave_an_orphan_variant()
    {
        // Learn the variant names of hero.jpg from a first export.
        var learn = PlanOf(("/p1", Md("![Hero](hero.jpg)")));
        await using (var first = Build(learn, dist: Path.Combine(_root, "dist-learn"))) await Export(first);
        var heroVariant = Variants(Path.Combine(_root, "dist-learn")).First(v => v.Contains(".480w."));
        var poisonRel = heroVariant.Replace("hero.", "HERO.", StringComparison.Ordinal); // same path in another casing, another key
        var poisonFile = Path.Combine(_root, "poison.webp");
        File.WriteAllBytes(poisonFile, [1, 2, 3]);

        var plan = PlanOf(("/p1", Md("![Hero](hero.jpg) ![Other](other.jpg)", s => { s.PoisonRel = poisonRel; s.PoisonFile = poisonFile; })));
        await using var app = Build(plan);
        await Export(app); // must not throw

        var html = Page(Dist, "p1");
        Assert.Contains("<img src=\"/posts/a/hero.jpg\" alt=\"Hero\" />", html); // the conflicting image stays plain
        Assert.Single(Regex.Matches(html, "<picture>")); // the good image is processed
        Assert.Single(_log, m => m.StartsWith("warning BEVEL134:", StringComparison.Ordinal));

        var written = Variants(Dist);
        Assert.DoesNotContain(written, v => v.Contains("hero.", StringComparison.Ordinal) && !v.Contains("HERO.", StringComparison.Ordinal)); // no orphan hero variant
        var referenced = SrcsetUrls(html).Select(u => u.TrimStart('/')).ToHashSet(StringComparer.Ordinal);
        Assert.All(referenced, r => Assert.Contains(r, written));
        // Everything written is referenced, except the injected conflicting entry itself.
        Assert.All(written.Where(w => !string.Equals(w, poisonRel, StringComparison.Ordinal)), w => Assert.Contains(w, referenced));
        Assert.All(referenced, r => Assert.StartsWith("posts/a/other.", r));
    }

    [Fact]
    public async Task Two_served_files_differing_only_by_case_with_identical_bytes_do_not_fail_the_export()
    {
        // The reviewer's scenario with real files; needs a case-sensitive volume (Linux CI), skipped elsewhere.
        var probe = Path.Combine(_root, "CaseProbe");
        File.WriteAllText(probe, "x");
        Assert.SkipUnless(!File.Exists(probe.ToLowerInvariant()), "The temp volume is case-insensitive.");

        var fixtures = Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images");
        Directory.CreateDirectory(Path.Combine(WebRoot, "pics"));
        File.Copy(Path.Combine(fixtures, "baseline.jpg"), Path.Combine(WebRoot, "pics", "Hero.jpg"));
        File.Copy(Path.Combine(fixtures, "baseline.jpg"), Path.Combine(WebRoot, "pics", "hero.jpg"));

        var plan = PlanOf(("/p1", Md("![A](/pics/Hero.jpg) ![B](/pics/hero.jpg) ![O](other.jpg)")));
        await using var app = Build(plan);
        await Export(app);

        var html = Page(Dist, "p1");
        Assert.Contains("posts/a/other.", html);
        Assert.Contains("warning BEVEL134:", string.Join("\n", _log));
        var referenced = SrcsetUrls(html).Select(u => u.TrimStart('/')).ToHashSet(StringComparer.Ordinal);
        Assert.All(Variants(Dist), v => Assert.Contains(v, referenced)); // no orphan variant
    }

    private static void AddArticlesPrefix(string root, BevelOptions o) =>
        o.AssetFolders.Add(new BevelAssetFolder(Path.Combine(root, "Data", "Posts"), "/articles", "**/*.jpg", "**/*.svg", "**/*.gif", "**/*.png"));

    [Fact]
    public async Task One_directory_under_two_asset_prefixes_gives_each_url_its_own_files_and_markup()
    {
        var plan = PlanOf(
            ("/p1", Md("![A](/posts/a/hero.jpg) ![B](/articles/a/hero.jpg)", s => s.AssetBase = null)),
            ("/p2", Md("", s => { s.BevelImageSrc = "/articles/a/hero.jpg"; s.AssetBase = null; })),
            ("/p3", Md("", s => { s.BevelImageSrc = "/posts/a/hero.jpg"; s.AssetBase = null; })));
        await using var app = Build(plan, o => AddArticlesPrefix(_root, o));
        await Export(app);

        var p1 = Page(Dist, "p1");
        var pictures = Regex.Matches(p1, "<picture>.*?</picture>", RegexOptions.Singleline).Select(m => m.Value).ToArray();
        Assert.Equal(2, pictures.Length);
        Assert.Contains("src=\"/posts/a/hero.jpg\"", pictures[0]);
        Assert.Contains("srcset=\"/posts/a/hero.480w.", pictures[0]);
        Assert.DoesNotContain("/articles/", pictures[0]);
        Assert.Contains("src=\"/articles/a/hero.jpg\"", pictures[1]);
        Assert.Contains("srcset=\"/articles/a/hero.480w.", pictures[1]);
        Assert.DoesNotContain("/posts/", pictures[1]);

        Assert.Contains("src=\"/articles/a/hero.jpg\"", Page(Dist, "p2"));
        Assert.Contains("srcset=\"/articles/a/hero.480w.", Page(Dist, "p2"));
        Assert.Contains("src=\"/posts/a/hero.jpg\"", Page(Dist, "p3"));
        Assert.Contains("srcset=\"/posts/a/hero.480w.", Page(Dist, "p3"));

        var written = Variants(Dist);
        Assert.Equal(2, written.Count(v => v.StartsWith("posts/a/hero.", StringComparison.Ordinal)));
        Assert.Equal(2, written.Count(v => v.StartsWith("articles/a/hero.", StringComparison.Ordinal)));
        Assert.Equal(4, written.Length); // nothing orphaned, nothing duplicated
        Assert.Equal(2, app.Services.GetRequiredService<ImageVariantCache>().EncodeCount); // encoded once per width, not once per URL
        AssertIntegrity(Dist);
    }

    [Fact]
    public async Task Development_host_serves_both_prefixes_of_one_directory()
    {
        var plan = PlanOf(("/p1", Md("![A](/posts/a/hero.jpg) ![B](/articles/a/hero.jpg)", s => s.AssetBase = null)));
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root, EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.AssetFolders.Add(new BevelAssetFolder(Path.Combine(_root, "Data", "Posts"), "/posts", "**/*.jpg"));
            o.AssetFolders.Add(new BevelAssetFolder(Path.Combine(_root, "Data", "Posts"), "/articles", "**/*.jpg"));
        });
        builder.Services.AddSingleton(plan);
        builder.Services.AddBevelMarkdown();
        builder.Services.AddBevelImages();
        await using var app = builder.Build();
        app.MapStatic<P1>("/p1");
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        var html = await (await client.GetAsync("/p1", TestContext.Current.CancellationToken)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var urls = SrcsetUrls(html);
        Assert.Equal(4, urls.Length);
        Assert.Equal(2, urls.Count(u => u.StartsWith("/posts/", StringComparison.Ordinal)));
        Assert.Equal(2, urls.Count(u => u.StartsWith("/articles/", StringComparison.Ordinal)));
        Assert.Equal(4, app.Services.GetRequiredService<DevVariantRegistry>().Count);
        foreach (var url in urls)
        {
            var r = await client.GetAsync(url, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Equal("image/webp", r.Content.Headers.ContentType?.MediaType);
        }

        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Many_case_spellings_of_one_served_file_export_one_set_of_variants()
    {
        // Needs a case-insensitive volume (macOS, Windows); skipped on case-sensitive ones, where the real-file BEVEL134 test runs.
        var probe = Path.Combine(_root, "CaseProbe");
        File.WriteAllText(probe, "x");
        Assert.SkipUnless(File.Exists(probe.ToLowerInvariant()), "The temp volume is case-sensitive.");

        var url = "/posts/a/hero.jpg";
        var letters = url.Select((c, i) => (c, i)).Where(static x => char.IsLetter(x.c)).Select(static x => x.i).Take(10).ToArray();
        var spellings = Enumerable.Range(0, 60).Select(mask =>
        {
            var chars = url.ToCharArray();
            for (var b = 0; b < letters.Length; b++)
                if ((mask & (1 << b)) != 0) chars[letters[b]] = char.ToUpperInvariant(chars[letters[b]]);
            return new string(chars);
        }).Distinct().ToList();
        var plan = PlanOf(("/p1", Md(string.Join("\n\n", spellings.Select((u, i) => $"![I{i}]({u})")), s => s.AssetBase = null)));
        await using var app = Build(plan);
        await Export(app); // must succeed

        var html = Page(Dist, "p1");
        Assert.Single(Regex.Matches(html, "<picture>")); // one processed image
        Assert.Equal(2, Variants(Dist).Length); // one set of variants
        Assert.Equal(2, app.Services.GetRequiredService<ImageVariantCache>().EncodeCount); // what one image costs
        Assert.True(_log.Count(m => m.StartsWith("warning BEVEL134:", StringComparison.Ordinal)) >= 30);
        AssertIntegrity(Dist);
    }
}
