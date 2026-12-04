using System.Security.Cryptography;
using Bevel.Images.Internal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Bevel.Images.Tests;

/// <summary>
/// Safe defaults and where each is asserted:
/// defaults 480/960/1600, quality 80, lossless false, sizes 100vw, MaxSourcePixels 40,000,000 -> OptionsTests.Defaults;
/// no upscaling -> EncoderTests.Never_upscales + BevelImageRenderTests.SmallSourceHasNoWidthAboveItsOwn;
/// no larger-than-source WebP -> CacheTests.DroppedLarger_*, BevelImageRenderTests.VariantsLargerThanOriginalAreDropped*, MixOfKeptAndDropped*;
/// animated/SVG/GIF/WebP pass-through -> EncoderTests.*passes_through*, BevelImageRenderTests.SvgAndSkipped*;
/// resource limit -> EncoderTests.*max_pixels*, DiagnosticsTests.Bevel132_*;
/// source untouched after export -> this file.
/// </summary>
public sealed class SafeDefaultsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-imgs-" + Guid.NewGuid().ToString("N"));

    public SafeDefaultsTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot", "pics"));
        var fixtures = Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images");
        File.Copy(Path.Combine(fixtures, "baseline.jpg"), Path.Combine(_root, "wwwroot", "pics", "baseline.jpg"));
        File.Copy(Path.Combine(fixtures, "alpha.png"), Path.Combine(_root, "wwwroot", "pics", "alpha.png"));
        File.WriteAllText(Path.Combine(_root, "wwwroot", "pics", "logo.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private sealed class Page : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder b)
        {
            b.OpenComponent<BevelImage>(0);
            b.AddComponentParameter(1, nameof(BevelImage.Src), "/pics/baseline.jpg");
            b.AddComponentParameter(2, nameof(BevelImage.Alt), "");
            b.CloseComponent();
            b.OpenComponent<BevelImage>(3);
            b.AddComponentParameter(4, nameof(BevelImage.Src), "/pics/alpha.png");
            b.AddComponentParameter(5, nameof(BevelImage.Alt), "");
            b.CloseComponent();
            b.OpenComponent<BevelImage>(6);
            b.AddComponentParameter(7, nameof(BevelImage.Src), "/pics/logo.svg");
            b.AddComponentParameter(8, nameof(BevelImage.Alt), "");
            b.CloseComponent();
        }
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    [Fact]
    public async Task Sources_are_byte_identical_after_export_and_originals_are_copied_unchanged()
    {
        var sources = new[] { "baseline.jpg", "alpha.png", "logo.svg" }
            .ToDictionary(n => n, n => Hash(Path.Combine(_root, "wwwroot", "pics", n)));
        var before = Directory.GetFiles(Path.Combine(_root, "wwwroot"), "*", SearchOption.AllDirectories).Order().ToArray();

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddBevel(o => { o.ExportOnStart = false; o.OutputPath = Path.Combine(_root, "dist"); });
        builder.Services.AddBevelImages();
        await using var app = builder.Build();
        app.MapStatic<Page>("/");
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

        foreach (var (name, hash) in sources)
        {
            Assert.Equal(hash, Hash(Path.Combine(_root, "wwwroot", "pics", name)));
            Assert.Equal(hash, Hash(Path.Combine(_root, "dist", "pics", name)));
        }

        // No variant was written into the source tree, and SVG got none at all.
        Assert.Equal(before, Directory.GetFiles(Path.Combine(_root, "wwwroot"), "*", SearchOption.AllDirectories).Order().ToArray());
        Assert.DoesNotContain(Directory.GetFiles(Path.Combine(_root, "dist"), "*.webp", SearchOption.AllDirectories),
            f => Path.GetFileName(f).StartsWith("logo.", StringComparison.Ordinal));
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(_root, "dist"), "baseline.*.webp", SearchOption.AllDirectories));
    }

    [Fact]
    public void Component_defaults_match_the_plan()
    {
        var o = new BevelImagesOptions();
        Assert.Equal([480, 960, 1600], o.Widths);
        Assert.Equal(80, o.Quality);
        Assert.False(o.Lossless);
        Assert.Equal("100vw", o.Sizes);
        Assert.Equal(40_000_000, o.MaxSourcePixels);
        Assert.Empty(o.Rules);
    }
}
