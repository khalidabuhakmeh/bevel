using System.Text.RegularExpressions;
using Bevel.Images.Internal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Images.Tests;

public sealed class ExportIntegrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-imgx-" + Guid.NewGuid().ToString("N"));

    public ExportIntegrationTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot", "pics"));
        File.Copy(Fixture("baseline.jpg"), Path.Combine(_root, "wwwroot", "pics", "baseline.jpg"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private string Dist => Path.Combine(_root, "dist");

    private static string Fixture(string name)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "tests", "Fixtures", "Images"))) dir = Path.GetDirectoryName(dir);
        return Path.Combine(dir!, "tests", "Fixtures", "Images", name);
    }

    /// <summary>Toggles whether the pages use the image (the "remove the &lt;BevelImage&gt;" case).</summary>
    internal sealed class Switch
    {
        public bool UseImage = true;
        public string Src = "/pics/baseline.jpg";
        public bool ThrowAfterImage;
    }

    internal abstract class ImagePage : ComponentBase
    {
        [Inject] private Switch Use { get; set; } = null!;
        protected abstract string Title { get; }

        protected override void BuildRenderTree(RenderTreeBuilder b)
        {
            b.OpenElement(0, "h1");
            b.AddContent(1, Title);
            b.CloseElement();
            if (!Use.UseImage) return;
            b.OpenComponent<BevelImage>(2);
            b.AddComponentParameter(3, nameof(BevelImage.Src), Use.Src);
            b.AddComponentParameter(4, nameof(BevelImage.Alt), "photo");
            b.CloseComponent();
            if (Use.ThrowAfterImage) b.OpenComponent<Boom>(5);
            if (Use.ThrowAfterImage) b.CloseComponent();
        }
    }

    /// <summary>Fails the render after the image already recorded its variants.</summary>
    private sealed class Boom : ComponentBase
    {
        [Inject] private ImageRequirementCollector Collector { get; set; } = null!;
        [Inject] private BevelExportState State { get; set; } = null!;

        protected override async Task OnInitializedAsync()
        {
            // Wait (bounded, no timing assumption about the result) until the sibling image has recorded its variants.
            for (var i = 0; i < 1000 && Collector.Count(State.Run) == 0; i++) await Task.Delay(10);
            throw new InvalidOperationException("render failed");
        }
    }

    /// <summary>Runs before the Images contributor and deletes the cache files the pages just used.</summary>
    private sealed class CacheSaboteur : IBevelExportFileContributor
    {
        [Inject] private ImageVariantCache Cache { get; set; } = null!;

        public ValueTask ContributeAsync(BevelExportContributionContext context, CancellationToken ct)
        {
            var cache = context.Services.GetRequiredService<ImageVariantCache>();
            foreach (var f in Directory.GetFiles(cache.Directory, "*.webp", SearchOption.AllDirectories)) File.Delete(f);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class PageA : ImagePage { protected override string Title => "A"; }
    private sealed class PageB : ImagePage { protected override string Title => "B"; }

    private WebApplication Build(Switch sw, Action<BevelOptions>? configure = null, Action<WebApplication>? map = null, bool sabotage = false, Action<IServiceCollection>? services = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddBevel(o => { o.ExportOnStart = false; o.OutputPath = Dist; configure?.Invoke(o); });
        builder.Services.AddSingleton(sw);
        services?.Invoke(builder.Services);
        if (sabotage) builder.Services.AddBevelExportFileContributor<CacheSaboteur>();
        builder.Services.AddBevelImages();
        var app = builder.Build();
        app.MapStatic<PageA>("/a");
        app.MapStatic<PageB>("/b");
        map?.Invoke(app);
        return app;
    }

    private static Task Export(WebApplication app) =>
        app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

    private string[] WrittenVariants() =>
        Directory.Exists(Dist)
            ? Directory.GetFiles(Dist, "*.webp", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(Dist, f).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray()
            : [];

    private static IEnumerable<string> SrcsetUrls(string html) =>
        Regex.Match(html, "srcset=\"([^\"]+)\"").Groups[1].Value.Split(',').Select(c => c.Trim().Split(' ')[0]);

    private string Html(string route)
    {
        var dir = Path.Combine(Dist, route);
        var flat = Path.Combine(Dist, route + ".html");
        return File.ReadAllText(File.Exists(flat) ? flat : Path.Combine(dir, "index.html"));
    }

    [Fact]
    public async Task AvifIsOptIn_WrittenToTheExportAndListedBeforeWebP()
    {
        await using var off = Build(new Switch());
        await Export(off);
        Assert.Empty(Directory.GetFiles(Dist, "*.avif", SearchOption.AllDirectories));
        Assert.DoesNotContain("image/avif", Html("a"));
        var webpOnly = Html("a");

        Directory.Delete(Dist, true);
        await using var on = Build(new Switch(), services: s => s.Configure<BevelImagesOptions>(o => o.Avif = true));
        await Export(on);
        var avif = Directory.GetFiles(Dist, "*.avif", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Dist, f).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();
        Assert.NotEmpty(avif);
        Assert.Equal(WrittenVariants().Length, avif.Length);
        Assert.Contains("image/avif", File.ReadAllText(Path.Combine(Dist, ".bevel-output.json")));

        var html = Html("a");
        var avifAt = html.IndexOf("<source type=\"image/avif\"", StringComparison.Ordinal);
        var webpAt = html.IndexOf("<source type=\"image/webp\"", StringComparison.Ordinal);
        Assert.True(avifAt >= 0 && avifAt < webpAt, html);
        Assert.All(avif, a => Assert.Contains(a, html));
        // Turning AVIF on only adds a <source>: the rest of the page is the WebP-only page.
        Assert.Equal(webpOnly, System.Text.RegularExpressions.Regex.Replace(html, "<source type=\"image/avif\"[^>]*/>", ""));
    }

    [Fact]
    public async Task SharedImageIsWrittenOnceListedInManifestAndMatchesSrcset()
    {
        await using var app = Build(new Switch());
        await Export(app);

        var written = WrittenVariants();
        Assert.Equal(2, written.Length); // 480w and 640w; two pages, one file each
        var manifest = File.ReadAllText(Path.Combine(Dist, ".bevel-output.json"));
        Assert.All(written, w => Assert.Contains(w, manifest));
        Assert.Contains("image/webp", manifest);

        var a = SrcsetUrls(Html("a")).Select(u => u.TrimStart('/')).Order(StringComparer.Ordinal).ToArray();
        var b = SrcsetUrls(Html("b")).Select(u => u.TrimStart('/')).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(written, a);
        Assert.Equal(written, b);
        Assert.True(File.Exists(Path.Combine(Dist, "pics", "baseline.jpg")));
        Assert.Equal(0, app.Services.GetRequiredService<ImageRequirementCollector>().TotalCount); // the contributor released its run
    }

    [Fact]
    public async Task ReExportWithoutTheImageDeletesVariantsAndDoesNotCarryOver()
    {
        var sw = new Switch();
        await using var app = Build(sw);
        await Export(app);
        Assert.Equal(2, WrittenVariants().Length);

        sw.UseImage = false;
        await Export(app); // same process: the collector must start clean
        Assert.Empty(WrittenVariants());
        Assert.DoesNotContain(".webp", File.ReadAllText(Path.Combine(Dist, ".bevel-output.json")));
    }

    /// <summary>Exports once to learn a variant path, then provokes a clash with it (route or wwwroot asset) in a clean output directory.</summary>
    internal async Task<ImageDiagnosticException> ProvokeBevel135Async(bool route)
    {
        await using (var first = Build(new Switch())) await Export(first);
        var name = WrittenVariants()[0];
        Directory.Delete(Dist, true);
        if (!route)
            File.WriteAllText(Path.Combine(_root, "wwwroot", name.Replace('/', Path.DirectorySeparatorChar)), "not an image");

        await using var app = Build(new Switch(), map: route ? a => a.MapStatic("/" + name, () => BevelResults.Html("route")) : null);
        var ex = await Assert.ThrowsAsync<ImageDiagnosticException>(() => Export(app));
        Assert.Empty(WrittenVariants());
        Assert.False(File.Exists(Path.Combine(Dist, ".bevel-output.json")));
        Assert.Equal(0, app.Services.GetRequiredService<ImageRequirementCollector>().TotalCount); // the contributor released its run
        Assert.Contains(name, ex.Message);
        return ex;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task VariantPathClashingWithARouteOrAssetFailsWithBevel135BeforeAnyWrite(bool route)
    {
        var ex = await ProvokeBevel135Async(route);
        Assert.Equal("BEVEL135", ex.Code);
        var inner = Assert.IsType<BevelExportCollisionException>(ex.InnerException);
        Assert.Contains(route ? "route" : "asset", inner.FirstOwner);
        Assert.Contains("ImagesExportContributor", inner.SecondOwner);
        Assert.StartsWith("error BEVEL135: Image variant path '", ex.Message);
        Assert.Contains(route ? "collides with the route '/" : "collides with the asset '", ex.Message);
    }

    private string WebRoot => Path.Combine(_root, "wwwroot");

    private string[] WebRootVariants() =>
        Directory.GetFiles(WebRoot, "*.webp", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(WebRoot, f).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();

    [Fact]
    public async Task ExportingIntoWwwrootTwiceInOneProcessSucceedsWithoutEncodingAgain()
    {
        await using var app = Build(new Switch(), o => o.OutputPath = WebRoot);
        await Export(app);
        var first = WebRootVariants();
        Assert.Equal(2, first.Length);
        var cache = app.Services.GetRequiredService<ImageVariantCache>();
        var encodes = cache.EncodeCount;

        await Export(app); // regression: previously BEVEL135 against the previous export's own output
        Assert.Equal(first, WebRootVariants());
        Assert.Equal(encodes, cache.EncodeCount);
        var manifest = File.ReadAllText(Path.Combine(WebRoot, ".bevel-output.json"));
        Assert.All(first, v => Assert.Contains(v, manifest));
    }

    [Fact]
    public async Task ExportingIntoWwwrootTwiceWithAFreshHostSucceedsWithZeroEncodes()
    {
        await using (var one = Build(new Switch(), o => o.OutputPath = WebRoot)) await Export(one);
        var first = WebRootVariants();

        await using var two = Build(new Switch(), o => o.OutputPath = WebRoot); // like a second `--bevel-build` process
        await Export(two);
        Assert.Equal(first, WebRootVariants());
        Assert.Equal(0, two.Services.GetRequiredService<ImageVariantCache>().EncodeCount);
        Assert.Contains(first[0], File.ReadAllText(Path.Combine(WebRoot, ".bevel-output.json")));
    }

    [Fact]
    public async Task AssetFolderFileExcludedByPatternIsNotACollision()
    {
        await using (var first = Build(new Switch())) await Export(first);
        var name = WrittenVariants()[0];
        Directory.Delete(Dist, true);
        var assets = Path.Combine(_root, "extra");
        Directory.CreateDirectory(Path.Combine(assets, "pics"));
        File.WriteAllText(Path.Combine(assets, name.Replace('/', Path.DirectorySeparatorChar)), "never exported");

        // The folder only exports *.txt, so the same-named .webp is not an output and core sees no collision.
        await using var app = Build(new Switch(), o => o.AssetFolders.Add(new BevelAssetFolder(assets, "/", "*.txt")));
        await Export(app);
        Assert.Contains(name, WrittenVariants());
        Assert.NotEqual("never exported", File.ReadAllText(Path.Combine(Dist, name.Replace('/', Path.DirectorySeparatorChar))));
    }

    [Fact]
    public async Task RouteUnderPathBaseIsNotAFalseCollision()
    {
        await using (var first = Build(new Switch())) await Export(first);
        var name = WrittenVariants()[0];
        Directory.Delete(Dist, true);

        // Output paths never include the PathBase: this route writes 'repo/...' (a different file), so there is no clash.
        await using var app = Build(new Switch(), o => o.PathBase = "/repo",
            a => a.MapStatic("/repo/" + name, () => BevelResults.Html("route")));
        await Export(app);
        Assert.Contains(name, WrittenVariants());
    }

    [Fact]
    public async Task CaseDistinctPathOnACaseSensitiveVolumeIsNotACollision()
    {
        var probe = Path.Combine(_root, "CaseProbe");
        File.WriteAllText(probe, "x");
        Assert.SkipUnless(!File.Exists(probe.ToLowerInvariant()), "The temp volume is case-insensitive.");

        await using (var first = Build(new Switch())) await Export(first);
        var name = WrittenVariants()[0];
        Directory.Delete(Dist, true);
        var cased = Path.Combine(_root, "wwwroot", "pics", Path.GetFileName(name).ToUpperInvariant());
        File.WriteAllText(cased, "other file");

        await using var app = Build(new Switch());
        await Export(app);
        Assert.Contains(name, WrittenVariants());
    }

    [Fact]
    public async Task FailedRenderDoesNotLeakVariantsIntoALaterExportWithoutImages()
    {
        var sw = new Switch { ThrowAfterImage = true };
        await using var app = Build(sw);
        await Assert.ThrowsAnyAsync<Exception>(() => Export(app));

        sw.ThrowAfterImage = false;
        sw.UseImage = false;
        await Export(app);
        Assert.Empty(WrittenVariants());
    }

    [Fact]
    public async Task FailedRenderDoesNotLeakVariantsIntoALaterExportWithAnotherImage()
    {
        File.Copy(Fixture("progressive.jpg"), Path.Combine(_root, "wwwroot", "pics", "progressive.jpg"));
        var sw = new Switch { ThrowAfterImage = true };
        await using var app = Build(sw);
        await Assert.ThrowsAnyAsync<Exception>(() => Export(app));

        sw.ThrowAfterImage = false;
        sw.Src = "/pics/progressive.jpg";
        await Export(app);
        var written = WrittenVariants();
        Assert.NotEmpty(written);
        Assert.All(written, w => Assert.StartsWith("pics/progressive.", w));
    }

    [Fact]
    public async Task VariantDeletedFromCacheMidExportFailsClearlyAndResetsTheCollector()
    {
        await using var app = Build(new Switch(), sabotage: true);
        var ex = await Assert.ThrowsAsync<ImageDiagnosticException>(() => Export(app));
        Assert.Contains("deleted from the image cache", ex.Message);
        Assert.Contains("Run the export again", ex.Message);
        Assert.Equal(0, app.Services.GetRequiredService<ImageRequirementCollector>().TotalCount); // the contributor released its run
        Assert.Empty(WrittenVariants());
    }

    [Fact]
    public async Task EncodeStageFailureOfALaterWidthWritesNoVariantTheHtmlDoesNotReference()
    {
        await using var app = Build(new Switch(), services: s => s.AddSingleton<IImageEncoder>(new DiagnosticsTests.KeepFirstFailSecond()));
        await Export(app);
        Assert.Empty(WrittenVariants());
        Assert.DoesNotContain("srcset", Html("a"));
        Assert.DoesNotContain("srcset", Html("b"));
        Assert.DoesNotContain(".webp", File.ReadAllText(Path.Combine(Dist, ".bevel-output.json")));
    }
}
