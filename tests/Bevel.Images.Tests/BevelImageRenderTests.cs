using System.Text.RegularExpressions;
using Bevel.Images.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Bevel.Images.Tests;

public sealed class BevelImageRenderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-imgr-" + Guid.NewGuid().ToString("N"));
    private readonly string _web;

    public BevelImageRenderTests()
    {
        _web = Path.Combine(_root, "wwwroot");
        Directory.CreateDirectory(Path.Combine(_web, "pics"));
        File.Copy(Fixture("baseline.jpg"), Path.Combine(_web, "pics", "baseline.jpg"));
        File.Copy(Fixture("alpha.png"), Path.Combine(_web, "pics", "alpha.png"));
        File.WriteAllText(Path.Combine(_web, "pics", "logo.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"/>");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private static string Fixture(string name)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "tests", "Fixtures", "Images"))) dir = Path.GetDirectoryName(dir);
        return Path.Combine(dir!, "tests", "Fixtures", "Images", name);
    }

    private sealed class PrefixLinks(string prefix) : ISiteLinks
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

    private ServiceProvider Services(bool export, string pathBase = "", Action<BevelImagesOptions>? configure = null)
    {
        var s = new ServiceCollection();
        s.AddLogging();
        s.Configure<BevelOptions>(o => { o.PathBase = pathBase; o.ExportOnStart = export; });
        s.AddSingleton<ISiteLinks>(new PrefixLinks(pathBase));
        s.AddSingleton<IWebHostEnvironment>(new Env(_root, _web));
        s.AddBevelImages(configure);
        var sp = s.BuildServiceProvider();
        // Core marks every export scope active; the component keys its export-vs-dev branch on it.
        if (export) sp.GetRequiredService<BevelExportState>().Activate(new Dictionary<BevelEndpointRegistration, HashSet<string>>(), run: ImageRequirementCollector.DefaultRun);
        return sp;
    }

    private static async Task<string> Render(ServiceProvider sp, Dictionary<string, object?> p)
    {
        await using var r = new HtmlRenderer(sp, NullLoggerFactory.Instance);
        return await r.Dispatcher.InvokeAsync(async () =>
            (await r.RenderComponentAsync<BevelImage>(ParameterView.FromDictionary(p))).ToHtmlString());
    }

    private static string[] SrcsetWidths(string html) =>
        Regex.Matches(html, @"\s(\d+)w(?:,|"")").Select(m => m.Groups[1].Value).ToArray();

    [Fact]
    public async Task ExportRendersPictureAndRecordsVariants()
    {
        await using var sp = Services(true);
        var html = await Render(sp, new() { ["Src"] = "/pics/baseline.jpg", ["Alt"] = "A <b>pic</b>" });

        Assert.StartsWith("<picture><source type=\"image/webp\" srcset=\"", html);
        Assert.Matches(@"/pics/baseline\.480w\.[0-9a-f]{8}\.webp 480w, /pics/baseline\.640w\.[0-9a-f]{8}\.webp 640w""", html);
        Assert.Contains("sizes=\"100vw\"", html);
        Assert.Contains("<img src=\"/pics/baseline.jpg\" width=\"640\" height=\"480\" alt=\"A &lt;b&gt;pic&lt;/b&gt;\" loading=\"lazy\" decoding=\"async\"", html);
        Assert.DoesNotContain("fetchpriority", html);
        // The fallback img has no srcset of its own.
        Assert.DoesNotContain("<img src=\"/pics/baseline.jpg\" srcset", html);

        var snap = sp.GetRequiredService<ImageRequirementCollector>().Snapshot();
        Assert.Equal(2, snap.Count);
        Assert.All(snap, e => Assert.True(File.Exists(e.Value.CachePath)));
        Assert.Equal(0, sp.GetRequiredService<DevVariantRegistry>().Count);
    }

    [Fact]
    public async Task SmallSourceHasNoWidthAboveItsOwn()
    {
        await using var sp = Services(true);
        var html = await Render(sp, new() { ["Src"] = "/pics/baseline.jpg", ["Alt"] = "", ["Widths"] = new[] { 320, 960, 1600 } });
        Assert.Equal(["320", "640"], SrcsetWidths(html));
        Assert.DoesNotContain("960w", html);
    }

    [Fact]
    public async Task DevRegistersInsteadOfCollectingWithSameSrcset()
    {
        await using var sp = Services(false);
        var html = await Render(sp, new() { ["Src"] = "/pics/baseline.jpg", ["Alt"] = "x", ["Widths"] = new[] { 320, 960 } });
        Assert.Equal(["320", "640"], SrcsetWidths(html));
        Assert.Empty(sp.GetRequiredService<ImageRequirementCollector>().Snapshot());
        var reg = sp.GetRequiredService<DevVariantRegistry>();
        Assert.Equal(2, reg.Count);
        var rel = Regex.Match(html, @"/(pics/baseline\.320w\.[0-9a-f]{8}\.webp)").Groups[1].Value;
        var v = reg.TryGet("/" + rel);
        Assert.NotNull(v);
        Assert.Equal(Path.Combine(_web, "pics", "baseline.jpg"), v.SourcePath);
        Assert.Equal(new VariantSpec(320, 80, false), v.Spec);
    }

    [Theory]
    [InlineData("/repo/pics/baseline.jpg")]
    [InlineData("/pics/baseline.jpg")]
    public async Task PathBaseIsAppliedOnceToSrcAndSrcset(string src)
    {
        await using var sp = Services(true, "/repo");
        var html = await Render(sp, new() { ["Src"] = src, ["Alt"] = "" });
        Assert.Contains("srcset=\"/repo/pics/baseline.480w.", html);
        Assert.Contains("<img src=\"/repo/pics/baseline.jpg\"", html);
        Assert.DoesNotContain("/repo/repo", html);
        // Collected output paths never carry the PathBase.
        Assert.All(sp.GetRequiredService<ImageRequirementCollector>().Snapshot(), e => Assert.StartsWith("pics/", e.Key));
        // Core's rewriter leaves already-prefixed URLs alone.
        Assert.Equal(html, BevelHtmlLinkRewriter.Rewrite(html, "/repo"));
    }

    [Fact]
    public async Task PriorityClassAndAttributes()
    {
        await using var sp = Services(true);
        var html = await Render(sp, new()
        {
            ["Src"] = "/pics/baseline.jpg", ["Alt"] = "", ["Priority"] = true, ["Class"] = "hero",
            ["Sizes"] = "(min-width: 800px) 800px, 100vw", ["data-x"] = "1",
        });
        Assert.Contains("loading=\"eager\"", html);
        Assert.Contains("fetchpriority=\"high\"", html);
        Assert.DoesNotContain("loading=\"lazy\"", html);
        Assert.Contains("class=\"hero\"", html);
        Assert.Contains("data-x=\"1\"", html);
        Assert.Contains("sizes=\"(min-width: 800px) 800px, 100vw\"", html);
    }

    [Fact]
    public async Task SvgAndSkippedRulePassThroughAsPlainImg()
    {
        await using var sp = Services(true, configure: o => o.Rules.Add("pics/alpha.png", r => r.Skip = true));
        var svg = await Render(sp, new() { ["Src"] = "/pics/logo.svg", ["Alt"] = "logo" });
        Assert.Equal("<img src=\"/pics/logo.svg\" width=\"10\" height=\"10\" alt=\"logo\" loading=\"lazy\" decoding=\"async\" />", svg);
        var skipped = await Render(sp, new() { ["Src"] = "/pics/alpha.png", ["Alt"] = "" });
        Assert.DoesNotContain("<picture", skipped);
        Assert.Empty(sp.GetRequiredService<ImageRequirementCollector>().Snapshot());
    }

    [Fact]
    public async Task ComponentParametersBeatRules()
    {
        await using var sp = Services(true, configure: o => o.Rules.Add("pics/**", r => r.Widths = [200]));
        var byRule = await Render(sp, new() { ["Src"] = "/pics/baseline.jpg", ["Alt"] = "" });
        Assert.Equal(["200", "640"], SrcsetWidths(byRule));
        var byParam = await Render(sp, new() { ["Src"] = "/pics/baseline.jpg", ["Alt"] = "", ["Widths"] = new[] { 300 }, ["Sizes"] = "50vw" });
        Assert.Equal(["300", "640"], SrcsetWidths(byParam));
        Assert.Contains("sizes=\"50vw\"", byParam);
    }

    [Fact]
    public async Task VariantsLargerThanOriginalAreDroppedAndNothingIsRecorded()
    {
        // Lossless WebP of a lossy JPEG is far larger than the original, so every variant is dropped.
        await using var sp = Services(true, configure: o => o.Lossless = true);
        var html = await Render(sp, new() { ["Src"] = "/pics/baseline.jpg", ["Alt"] = "" });
        Assert.DoesNotContain("<picture", html);
        Assert.DoesNotContain("srcset", html);
        Assert.Contains("<img src=\"/pics/baseline.jpg\" width=\"640\" height=\"480\"", html);
        Assert.Empty(sp.GetRequiredService<ImageRequirementCollector>().Snapshot());

        await using var dev = Services(false, configure: o => o.Lossless = true);
        var devHtml = await Render(dev, new() { ["Src"] = "/pics/baseline.jpg", ["Alt"] = "" });
        Assert.DoesNotContain("srcset", devHtml);
        Assert.Equal(0, dev.GetRequiredService<DevVariantRegistry>().Count);
    }

    [Fact]
    public async Task MissingSourceThrowsInExportAndWarnsInDev()
    {
        await using var export = Services(true);
        var ex = await Assert.ThrowsAsync<ImageDiagnosticException>(() =>
            Render(export, new() { ["Src"] = "/pics/missing.jpg", ["Alt"] = "" }));
        Assert.Equal("BEVEL131", ex.Code);

        await using var dev = Services(false);
        var html = await Render(dev, new() { ["Src"] = "/pics/missing.jpg", ["Alt"] = "" });
        Assert.Equal("<img src=\"/pics/missing.jpg\" alt=\"\" loading=\"lazy\" decoding=\"async\" />", html);
    }

    [Fact]
    public async Task MixOfKeptAndDroppedWidthsListsExactlyTheKeptOnes()
    {
        // At quality 100 the 640w WebP is not smaller than the 15 KB JPEG, but a 200w one is.
        foreach (var export in new[] { true, false })
        {
            await using var sp = Services(export);
            var html = await Render(sp, new() { ["Src"] = "/pics/baseline.jpg", ["Alt"] = "", ["Quality"] = 100, ["Widths"] = new[] { 200 } });
            var cache = sp.GetRequiredService<ImageVariantCache>();
            var full = await cache.GetOrCreateAsync(Path.Combine(_web, "pics", "baseline.jpg"), new VariantSpec(640, 100, false), TestContext.Current.CancellationToken);
            Assert.Equal(VariantOutcome.DroppedLarger, full.Outcome);
            Assert.Equal(["200"], SrcsetWidths(html));
            Assert.Contains("<picture>", html);
        }
    }

    [Fact]
    public async Task RealSiteLinksUnderPathBaseApplyPrefixOnceWithFlatHtml()
    {
        var s = new ServiceCollection();
        s.AddLogging();
        s.Configure<BevelOptions>(o => { o.PathBase = "/repo"; o.OutputStyle = BevelOutputStyle.FlatHtml; o.ExportOnStart = true; });
        s.AddSingleton<IWebHostEnvironment>(new Env(_root, _web));
        s.AddBevel();
        s.AddBevelImages();
        await using var sp = s.BuildServiceProvider();
        await using var scope = sp.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BevelExportState>().Activate(new Dictionary<BevelEndpointRegistration, HashSet<string>>(), run: ImageRequirementCollector.DefaultRun);
        await using var r = new HtmlRenderer(scope.ServiceProvider, NullLoggerFactory.Instance);
        var html = await r.Dispatcher.InvokeAsync(async () =>
            (await r.RenderComponentAsync<BevelImage>(ParameterView.FromDictionary(
                new Dictionary<string, object?> { ["Src"] = "/pics/baseline.jpg", ["Alt"] = "" }))).ToHtmlString());
        Assert.Contains("srcset=\"/repo/pics/baseline.480w.", html);
        Assert.Contains("<img src=\"/repo/pics/baseline.jpg\"", html);
        Assert.DoesNotContain("/repo/repo", html);
        Assert.DoesNotContain(".html", html);
    }
}
