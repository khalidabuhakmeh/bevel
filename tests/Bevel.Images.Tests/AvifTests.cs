using Bevel.Images.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Bevel.Images.Tests;

/// <summary>Opt-in AVIF: options and rules, preparation, cache identity and markup.</summary>
public sealed class AvifTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-avif-" + Guid.NewGuid().ToString("N"));
    private readonly string _web;

    public AvifTests()
    {
        _web = Path.Combine(_root, "wwwroot");
        Directory.CreateDirectory(Path.Combine(_web, "pics"));
        foreach (var f in new[] { "baseline.jpg", "rgb8.png" })
            File.Copy(Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images", f), Path.Combine(_web, "pics", f));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private sealed class Links : ISiteLinks
    {
        public string To(object item) => throw new NotSupportedException();
        public string To<TPage>(object itemOrRouteValues) where TPage : IComponent => throw new NotSupportedException();
        public string To<TPage>() where TPage : IComponent => throw new NotSupportedException();
        public string Asset(string path) => path;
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

    private ServiceProvider Start(Action<BevelImagesOptions>? configure = null, IImageEncoder? encoder = null)
    {
        var s = new ServiceCollection();
        s.AddLogging();
        s.Configure<BevelOptions>(_ => { });
        s.AddSingleton<ISiteLinks>(new Links());
        s.AddSingleton<IWebHostEnvironment>(new Env(_root, _web));
        if (encoder is not null) s.AddSingleton(encoder);
        s.AddBevelImages(configure);
        return s.BuildServiceProvider();
    }

    private static async Task<BevelPreparedImage> Prepare(ServiceProvider root, BevelImageRequest request)
    {
        using var scope = root.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IBevelImages>().PrepareAsync(request, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Default_is_webp_only()
    {
        using var root = Start();
        var p = await Prepare(root, new BevelImageRequest("/pics/baseline.jpg"));
        Assert.True(p.IsOptimized);
        Assert.Null(p.AvifSrcSet);
        Assert.Empty(p.AvifVariants);
        Assert.DoesNotContain("avif", ImageMarkupWriter.Write(p, "x"));
    }

    [Fact]
    public async Task Enabled_in_options_lists_avif_variants_next_to_webp()
    {
        using var root = Start(o => o.Avif = true);
        var p = await Prepare(root, new BevelImageRequest("/pics/baseline.jpg"));
        Assert.NotNull(p.AvifSrcSet);
        Assert.All(p.AvifVariants, v => Assert.EndsWith(".avif", v.Url));
        Assert.All(p.Variants, v => Assert.EndsWith(".webp", v.Url));
        Assert.Equal(p.Variants.Select(v => v.Width), p.AvifVariants.Select(v => v.Width));
        var html = ImageMarkupWriter.Write(p, "x");
        Assert.True(html.IndexOf("type=\"image/avif\"", StringComparison.Ordinal) < html.IndexOf("type=\"image/webp\"", StringComparison.Ordinal));
        // Same widths, different paths and cache keys.
        Assert.Empty(p.AvifVariants.Select(v => v.Url).Intersect(p.Variants.Select(v => v.Url)));
    }

    [Fact]
    public async Task Request_and_rule_override_the_option()
    {
        using var on = Start(o => o.Avif = true);
        Assert.Null((await Prepare(on, new BevelImageRequest("/pics/baseline.jpg") { Avif = false })).AvifSrcSet);

        using var off = Start();
        Assert.NotNull((await Prepare(off, new BevelImageRequest("/pics/baseline.jpg") { Avif = true })).AvifSrcSet);

        using var rule = Start(o => o.Rules.Add("pics/baseline.jpg", r => r.Avif = true));
        Assert.NotNull((await Prepare(rule, new BevelImageRequest("/pics/baseline.jpg"))).AvifSrcSet);
        Assert.Null((await Prepare(rule, new BevelImageRequest("/pics/rgb8.png"))).AvifSrcSet);
    }

    [Fact]
    public async Task Quality_change_gives_new_paths_and_webp_paths_do_not_change()
    {
        using var a = Start(o => o.Avif = true);
        using var b = Start(o => { o.Avif = true; o.AvifQuality = 40; });
        using var c = Start();
        var pa = await Prepare(a, new BevelImageRequest("/pics/baseline.jpg"));
        var pb = await Prepare(b, new BevelImageRequest("/pics/baseline.jpg"));
        var pc = await Prepare(c, new BevelImageRequest("/pics/baseline.jpg"));
        Assert.NotEqual(pa.AvifSrcSet, pb.AvifSrcSet);
        Assert.Equal(pa.SrcSet, pb.SrcSet); // AVIF settings never touch WebP URLs
        Assert.Equal(pa.SrcSet, pc.SrcSet); // and enabling AVIF leaves them identical to the default output
    }

    [Fact]
    public void Avif_encoder_identity_differs_from_webp_and_specs_are_distinct()
    {
        var enc = new MeziantouImageEncoder();
        Assert.Equal(enc.EncoderVersion, enc.EncoderVersionFor(OutputFormat.WebP));
        Assert.NotEqual(enc.EncoderVersion, enc.EncoderVersionFor(OutputFormat.Avif));
        Assert.Contains("avif:effort=", enc.EncoderVersionFor(OutputFormat.Avif));
        var cache = new ImageVariantCache(enc, _root);
        var webp = cache.ComputeKey("abc", new VariantSpec(480, 60, false));
        var avif = cache.ComputeKey("abc", new VariantSpec(480, 60, false, OutputFormat.Avif));
        Assert.NotEqual(webp, avif);
        Assert.EndsWith(".avif", cache.VariantPath(avif, OutputFormat.Avif));
    }

    private sealed class AvifFailsEncoder : IImageEncoder
    {
        private readonly MeziantouImageEncoder _inner = new();
        public string EncoderVersion => _inner.EncoderVersion;
        public Task<ImageProbe> ProbeAsync(Stream source, string? fileName = null, CancellationToken cancellationToken = default) =>
            _inner.ProbeAsync(source, fileName, cancellationToken);

        public Task<EncodeResult> EncodeAsync(Stream source, VariantSpec spec, Stream output, string? fileName = null,
            CancellationToken cancellationToken = default) =>
            spec.Format == OutputFormat.Avif
                ? Task.FromResult(new EncodeResult(false, 0, 0, PassThroughReason.Unreadable, "boom"))
                : _inner.EncodeAsync(source, spec, output, fileName, cancellationToken);
    }

    [Fact]
    public async Task A_failing_avif_encode_keeps_webp()
    {
        using var root = Start(o => o.Avif = true, new AvifFailsEncoder());
        var p = await Prepare(root, new BevelImageRequest("/pics/baseline.jpg"));
        Assert.True(p.IsOptimized);
        Assert.Null(p.AvifSrcSet);
    }

    [Fact]
    public void Options_validate_avif_quality()
    {
        var o = new BevelImagesOptions { AvifQuality = 0 };
        o.Rules.Add("**", r => r.AvifQuality = 101);
        var errors = ImagesOptionsValidator.Errors(o);
        Assert.Contains(errors, e => e.Contains("AvifQuality 0", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("AvifQuality 101", StringComparison.Ordinal));
        Assert.False(new BevelImagesOptions().Avif);
        Assert.Equal(60, new BevelImagesOptions().AvifQuality);
    }

    private static BevelPreparedImage Pair(bool avif) => new("/a.jpg", 100, 50, "/a.100w.h.webp 100w", "100vw", "image/webp", new BevelPreparedImage("/d.jpg", 100, 50, "/d.100w.h.webp 100w", "100vw", "image/webp", null)
    {
        AvifSrcSet = avif ? "/d.100w.h.avif 100w" : null,
        AvifVariants = avif ? [new BevelImageVariant("/d.100w.h.avif", 100)] : [],
    })
    {
        AvifSrcSet = avif ? "/a.100w.h.avif 100w" : null,
        AvifVariants = avif ? [new BevelImageVariant("/a.100w.h.avif", 100)] : [],
    };

    [Fact]
    public void Writer_puts_avif_before_webp_for_light_and_dark_media()
    {
        var html = ImageMarkupWriter.Write(Pair(true), "x");
        const string m = "media=\"(prefers-color-scheme: dark)\"";
        Assert.StartsWith($"<picture><source {m} type=\"image/avif\" srcset=\"/d.100w.h.avif 100w\" sizes=\"100vw\" />" +
                          $"<source {m} type=\"image/webp\" srcset=\"/d.100w.h.webp 100w\" sizes=\"100vw\" />" +
                          $"<source {m} srcset=\"/d.jpg\" />" +
                          "<source type=\"image/avif\" srcset=\"/a.100w.h.avif 100w\" sizes=\"100vw\" />" +
                          "<source type=\"image/webp\" srcset=\"/a.100w.h.webp 100w\" sizes=\"100vw\" /><img", html);
    }

    [Fact]
    public void Writer_puts_avif_before_webp_in_each_attribute_mode_picture()
    {
        var html = ImageMarkupWriter.Write(Pair(true), "x", themeMode: BevelImageTheme.Attribute);
        Assert.StartsWith("<picture data-bevel-theme=\"light\"><source type=\"image/avif\" srcset=\"/a.100w.h.avif 100w\" sizes=\"100vw\" /><source type=\"image/webp\"", html);
        Assert.Contains("<picture data-bevel-theme=\"dark\"><source type=\"image/avif\" srcset=\"/d.100w.h.avif 100w\" sizes=\"100vw\" /><source type=\"image/webp\"", html);
    }

    [Fact]
    public void Writer_output_without_avif_is_unchanged()
    {
        var html = ImageMarkupWriter.Write(Pair(false), "x");
        Assert.DoesNotContain("avif", html);
        Assert.StartsWith("<picture><source media=\"(prefers-color-scheme: dark)\" type=\"image/webp\"", html);
    }

    [Fact]
    public void Variant_paths_are_deterministic_per_format()
    {
        var w = VariantPathBuilder.Build("/pics/a.jpg", 480, "0123456789abcdef");
        var a = VariantPathBuilder.Build("/pics/a.jpg", 480, "0123456789abcdef", OutputFormat.Avif);
        Assert.Equal("pics/a.480w.01234567.webp", w);
        Assert.Equal("pics/a.480w.01234567.avif", a);
    }
}
