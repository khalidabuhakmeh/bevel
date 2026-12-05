using System.Text.RegularExpressions;
using Bevel.Images.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Bevel.Images.Tests;

/// <summary>The Bevel.Images implementation of core's internal IBevelResponsiveImages seam (what Bevel.Markdown consumes).</summary>
public sealed class MarkdownSeamTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-imgm-" + Guid.NewGuid().ToString("N"));
    private readonly string _web;
    private readonly List<string> _log = [];

    public MarkdownSeamTests()
    {
        _web = Path.Combine(_root, "wwwroot");
        Directory.CreateDirectory(Path.Combine(_web, "pics"));
        var fixtures = Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images");
        File.Copy(Path.Combine(fixtures, "baseline.jpg"), Path.Combine(_web, "pics", "baseline.jpg"));
        File.WriteAllText(Path.Combine(_web, "pics", "logo.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
        File.WriteAllBytes(Path.Combine(_web, "pics", "anim.gif"), AnimatedGif());
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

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

    private sealed class Links(string prefix) : ISiteLinks
    {
        public string To(object item) => throw new NotSupportedException();
        public string To<TPage>(object itemOrRouteValues) where TPage : IComponent => throw new NotSupportedException();
        public string To<TPage>() where TPage : IComponent => throw new NotSupportedException();
        public string Asset(string path) => path.StartsWith('/') && !path.StartsWith("//") ? prefix + path : path;
    }

    private sealed class Env(string root, string web) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "t";
        public IFileProvider WebRootFileProvider { get; set; } = new PhysicalFileProvider(web);
        public string WebRootPath { get; set; } = web;
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new PhysicalFileProvider(root);
    }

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

    private sealed record Setup(ServiceProvider Root, IServiceScope Scope, IBevelResponsiveImages Seam, object? Run) : IDisposable
    {
        public void Dispose()
        {
            Scope.Dispose();
            Root.Dispose();
        }
    }

    private Setup Start(bool export, string pathBase = "", Action<BevelImagesOptions>? configure = null)
    {
        var s = new ServiceCollection();
        s.AddLogging(b => b.AddProvider(new ListLogger(_log)));
        s.Configure<BevelOptions>(o => o.PathBase = pathBase);
        s.AddSingleton<ISiteLinks>(new Links(pathBase));
        s.AddSingleton<IWebHostEnvironment>(new Env(_root, _web));
        s.AddBevelImages(configure);
        var root = s.BuildServiceProvider();
        var scope = root.CreateScope();
        object? run = null;
        if (export)
        {
            run = new object();
            scope.ServiceProvider.GetRequiredService<BevelExportState>()
                .Activate(new Dictionary<BevelEndpointRegistration, HashSet<string>>(), run: run);
        }

        return new Setup(root, scope, scope.ServiceProvider.GetRequiredService<IBevelResponsiveImages>(), run);
    }

    private static ValueTask<BevelResponsiveImage?> Prepare(Setup s, string src, string? sizes = null) =>
        s.Seam.PrepareAsync(new BevelResponsiveImageRequest(src, sizes), TestContext.Current.CancellationToken);

    [Fact]
    public async Task Registered_scoped_and_idempotent()
    {
        var c = new ServiceCollection();
        c.AddBevelImages();
        c.AddBevelImages();
        var d = Assert.Single(c, x => x.ServiceType == typeof(IBevelResponsiveImages));
        Assert.Equal(ServiceLifetime.Scoped, d.Lifetime);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Switch_off_returns_null_and_records_nothing()
    {
        using var s = Start(export: true, configure: o => o.ProcessMarkdownImages = false);
        Assert.Null(await Prepare(s, "/pics/baseline.jpg"));
        Assert.Equal(0, s.Root.GetRequiredService<ImageRequirementCollector>().TotalCount);
        Assert.Empty(_log);
    }

    [Fact]
    public async Task Unresolved_local_image_in_export_warns_BEVEL131_returns_null_and_does_not_throw()
    {
        using var s = Start(export: true);
        Assert.Null(await Prepare(s, "/missing.jpg"));
        var m = Assert.Single(_log);
        Assert.StartsWith("warning BEVEL131:", m);
        Assert.Contains("/bevel/reference/diagnostics/bevel131/", m);
    }

    [Theory]
    [InlineData("/pics/logo.svg")]
    [InlineData("/pics/anim.gif")]
    public async Task Svg_and_animated_gif_return_null_and_record_nothing(string src)
    {
        using var s = Start(export: true);
        Assert.Null(await Prepare(s, src));
        Assert.Empty(s.Root.GetRequiredService<ImageRequirementCollector>().Snapshot(s.Run));
    }

    [Fact]
    public async Task Skip_rule_returns_null()
    {
        using var s = Start(export: true, configure: o => o.Rules.Add("pics/**", r => r.Skip = true));
        Assert.Null(await Prepare(s, "/pics/baseline.jpg"));
        Assert.Equal(0, s.Root.GetRequiredService<ImageRequirementCollector>().TotalCount);
    }

    [Fact]
    public async Task Oversized_source_warns_BEVEL132_and_returns_null()
    {
        using var s = Start(export: true, configure: o => o.MaxSourcePixels = 1000);
        Assert.Null(await Prepare(s, "/pics/baseline.jpg"));
        var m = Assert.Single(_log);
        Assert.StartsWith("warning BEVEL132:", m);
        Assert.Contains("/bevel/reference/diagnostics/bevel132/", m);
        Assert.Equal(0, s.Root.GetRequiredService<ImageRequirementCollector>().TotalCount);
    }

    [Fact]
    public async Task Kept_image_is_recorded_under_the_active_run_and_the_srcset_matches()
    {
        using var s = Start(export: true, configure: o => o.MarkdownSizes = "(min-width: 48rem) 48rem, 100vw");
        var r = await Prepare(s, "/pics/baseline.jpg");
        Assert.NotNull(r);
        Assert.Equal((640, 480), (r.Width, r.Height));
        Assert.Equal("/pics/baseline.jpg", r.FallbackSrc);
        Assert.Equal("(min-width: 48rem) 48rem, 100vw", r.Sizes);
        var urls = r.SrcSet.Split(", ").Select(c => c.Split(' ')[0]).Order().ToArray();
        var recorded = s.Root.GetRequiredService<ImageRequirementCollector>().Snapshot(s.Run).Select(e => "/" + e.Key).Order().ToArray();
        Assert.Equal(recorded, urls);
        Assert.Equal(2, urls.Length);
        Assert.Matches(@"^/pics/baseline\.480w\.[0-9a-f]{8}\.webp 480w, /pics/baseline\.640w\.[0-9a-f]{8}\.webp 640w$", r.SrcSet);
        Assert.Equal(0, s.Root.GetRequiredService<DevVariantRegistry>().Count);
    }

    [Fact]
    public async Task Request_sizes_win_over_options()
    {
        using var s = Start(export: true, configure: o => o.MarkdownSizes = "48rem");
        Assert.Equal("30vw", (await Prepare(s, "/pics/baseline.jpg", "30vw"))!.Sizes);
    }

    [Fact]
    public async Task Dev_mode_registers_variants_for_the_dev_middleware_and_records_nothing()
    {
        using var s = Start(export: false);
        var r = await Prepare(s, "/pics/baseline.jpg");
        Assert.NotNull(r);
        var reg = s.Root.GetRequiredService<DevVariantRegistry>();
        Assert.Equal(2, reg.Count);
        foreach (var c in r.SrcSet.Split(", "))
        {
            var v = reg.TryGet(c.Split(' ')[0]);
            Assert.NotNull(v);
            Assert.Equal(Path.Combine(_web, "pics", "baseline.jpg"), v.SourcePath);
            Assert.Equal("/pics/baseline.jpg", v.SourceUrl);
        }

        Assert.Equal(0, s.Root.GetRequiredService<ImageRequirementCollector>().TotalCount);
    }

    [Theory]
    [InlineData("/sub/pics/baseline.jpg")] // what AssetBase = Links.Asset(...) produces: the PathBase is already in the URL
    [InlineData("/pics/baseline.jpg")] // a URL without it resolves too
    public async Task A_url_that_already_includes_the_PathBase_resolves_and_is_prefixed_exactly_once(string src)
    {
        using var s = Start(export: true, pathBase: "/sub");
        var r = await Prepare(s, src);
        Assert.NotNull(r);
        Assert.Equal("/sub/pics/baseline.jpg", r.FallbackSrc);
        Assert.All(r.SrcSet.Split(", "), c => Assert.Matches(@"^/sub/pics/baseline\.\d+w\.[0-9a-f]{8}\.webp \d+w$", c));
        Assert.DoesNotContain("/sub/sub", r.SrcSet + r.FallbackSrc);
        // Output paths never include the PathBase.
        Assert.All(s.Root.GetRequiredService<ImageRequirementCollector>().Snapshot(s.Run), e => Assert.StartsWith("pics/", e.Key));
        // Core's link rewriter leaves the already-prefixed URLs alone.
        var html = $"<img src=\"{r.FallbackSrc}\" srcset=\"{r.SrcSet}\">";
        Assert.Equal(html, BevelHtmlLinkRewriter.Rewrite(html, "/sub"));
    }

    [Fact]
    public async Task Cancellation_propagates()
    {
        using var s = Start(export: true);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await s.Seam.PrepareAsync(new BevelResponsiveImageRequest("/pics/baseline.jpg", null), cts.Token));
    }

    [Fact]
    public async Task Request_sizes_win_over_rule_sizes_and_MarkdownSizes()
    {
        using var s = Start(export: true, configure: o =>
        {
            o.Sizes = "100vw";
            o.MarkdownSizes = "48rem";
            o.Rules.Add("pics/**", r => r.Sizes = "30vw");
        });
        Assert.Equal("30vw", (await Prepare(s, "/pics/baseline.jpg"))!.Sizes); // rule beats MarkdownSizes
        Assert.Equal("7vw", (await Prepare(s, "/pics/baseline.jpg", "7vw"))!.Sizes); // request beats the rule
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Blank_request_sizes_fall_back_down_the_precedence_chain(string? blank)
    {
        using var s = Start(export: true, configure: o => o.MarkdownSizes = "48rem");
        Assert.Equal("48rem", (await Prepare(s, "/pics/baseline.jpg", blank))!.Sizes);

        using var withRule = Start(export: true, configure: o =>
        {
            o.MarkdownSizes = "48rem";
            o.Rules.Add("pics/**", r => r.Sizes = "30vw");
        });
        Assert.Equal("30vw", (await Prepare(withRule, "/pics/baseline.jpg", blank))!.Sizes);

        using var plain = Start(export: true);
        Assert.Equal("100vw", (await Prepare(plain, "/pics/baseline.jpg", blank))!.Sizes);
    }

    [Theory]
    [InlineData("(min-width: 60rem) 40rem, 100vw")]
    [InlineData("\"><script>alert('x')</script> & 'quoted' \"more\"")]
    public async Task Unusual_request_sizes_are_returned_unchanged_without_throwing(string value)
    {
        using var s = Start(export: true);
        Assert.Equal(value, (await Prepare(s, "/pics/baseline.jpg", value))!.Sizes);

        var huge = new string('x', 100_000) + " 100vw";
        using var s2 = Start(export: true);
        Assert.Equal(huge, (await Prepare(s2, "/pics/baseline.jpg", huge))!.Sizes);
    }

    [Fact]
    public async Task Same_image_with_different_sizes_succeeds_with_identical_srcset_and_one_recorded_set()
    {
        using var s = Start(export: true);
        var a = await Prepare(s, "/pics/baseline.jpg", "100vw");
        var b = await Prepare(s, "/pics/baseline.jpg", "(min-width: 60rem) 40rem, 100vw");
        var c = await Prepare(s, "/pics/baseline.jpg");
        Assert.NotNull(a);
        Assert.Equal(a.SrcSet, b!.SrcSet);
        Assert.Equal(a.SrcSet, c!.SrcSet);
        Assert.NotEqual(a.Sizes, b.Sizes);
        Assert.Equal(2, s.Root.GetRequiredService<ImageRequirementCollector>().Snapshot(s.Run).Count);
        Assert.Equal(2, s.Root.GetRequiredService<ImageRequirementCollector>().TotalCount);

        using var dev = Start(export: false);
        await Prepare(dev, "/pics/baseline.jpg", "1vw");
        await Prepare(dev, "/pics/baseline.jpg", "2vw");
        Assert.Equal(2, dev.Root.GetRequiredService<DevVariantRegistry>().Count);
    }
}
