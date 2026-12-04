using System.Security.Cryptography;
using Bevel.Images.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Bevel.Images.Tests;

/// <summary>
/// Each BEVEL130-135 code, asserted together with its help URL through the real path that raises it.
/// BEVEL130: OptionsTests (also asserts the help URL). BEVEL131 export: ResolverTests (+ here for the dev warning).
/// BEVEL132/133 pass-through decisions: EncoderTests. This file adds the user-visible messages and the codes that had no help-URL assertion.
/// </summary>
public sealed class DiagnosticsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-imgd-" + Guid.NewGuid().ToString("N"));
    private readonly string _web;

    public DiagnosticsTests()
    {
        _web = Path.Combine(_root, "wwwroot");
        Directory.CreateDirectory(Path.Combine(_web, "pics"));
        File.Copy(Path.Combine(ImagesGoldenTests_Root(), "baseline.jpg"), Path.Combine(_web, "pics", "baseline.jpg"));
        File.WriteAllBytes(Path.Combine(_web, "pics", "corrupt.jpg"), [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4, 5, 6, 7, 8]);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private static string ImagesGoldenTests_Root() => Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images");

    private static string HelpFor(string code) => $"Help: https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/{code.ToLowerInvariant()}/";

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

    private sealed class ListLogger : ILoggerProvider, ILogger
    {
        public List<string> Messages { get; } = [];
        public ILogger CreateLogger(string c) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel l) => true;
        public void Log<TState>(LogLevel l, EventId e, TState s, Exception? x, Func<TState, Exception?, string> f)
        {
            lock (Messages) Messages.Add(f(s, x));
        }

        public void Dispose() { }
    }

    /// <summary>Probes fine, then reports a pass-through at the encode stage (the cache path the component uses per width).</summary>
    private sealed class EncodeStagePassThrough(PassThroughReason reason) : IImageEncoder
    {
        public string EncoderVersion => "fake";

        public Task<ImageProbe> ProbeAsync(Stream source, string? fileName = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ImageProbe(SourceImageFormat.Jpeg, 640, 480, false, false));

        public Task<EncodeResult> EncodeAsync(Stream source, VariantSpec spec, Stream output, string? fileName = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new EncodeResult(false, 0, 0, reason, "encode stage said no."));
    }

    /// <summary>Real encoder for the narrow widths, an encode-stage failure for wider ones (and always while <see cref="FailAll"/>).</summary>
    internal sealed class KeepFirstFailSecond : IImageEncoder
    {
        private readonly MeziantouImageEncoder _inner = new();
        public volatile bool FailAll;
        public volatile int FailAbove = 480;
        public string EncoderVersion => _inner.EncoderVersion;

        public Task<ImageProbe> ProbeAsync(Stream source, string? fileName = null, CancellationToken cancellationToken = default) =>
            _inner.ProbeAsync(source, fileName, cancellationToken);

        public Task<EncodeResult> EncodeAsync(Stream source, VariantSpec spec, Stream output, string? fileName = null,
            CancellationToken cancellationToken = default) =>
            FailAll || spec.Width > FailAbove
                ? Task.FromResult(new EncodeResult(false, 0, 0, PassThroughReason.Unreadable, "second width failed."))
                : _inner.EncodeAsync(source, spec, output, fileName, cancellationToken);
    }

    private ServiceProvider Services(ListLogger log, bool export, Action<BevelImagesOptions>? configure = null, IImageEncoder? encoder = null)
    {
        var s = new ServiceCollection();
        s.AddLogging(b => b.AddProvider(log));
        s.Configure<BevelOptions>(_ => { });
        s.AddSingleton<ISiteLinks>(new Links());
        s.AddSingleton<IWebHostEnvironment>(new Env(_root, _web));
        if (encoder is not null) s.AddSingleton(encoder);
        s.AddBevelImages(configure);
        var sp = s.BuildServiceProvider();
        if (export) sp.GetRequiredService<BevelExportState>().Activate(new Dictionary<BevelEndpointRegistration, HashSet<string>>(), run: ImageRequirementCollector.DefaultRun);
        return sp;
    }

    private static async Task<string> Render(ServiceProvider sp, string src, int? quality = null, int[]? widths = null)
    {
        await using var r = new HtmlRenderer(sp, Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        var p = new Dictionary<string, object?> { ["Src"] = src, ["Alt"] = "" };
        if (quality is not null) p["Quality"] = quality;
        if (widths is not null) p["Widths"] = widths;
        return await r.Dispatcher.InvokeAsync(async () => (await r.RenderComponentAsync<BevelImage>(ParameterView.FromDictionary(p))).ToHtmlString());
    }

    [Fact]
    public void Every_code_formats_with_its_help_url()
    {
        foreach (var code in new[]
                 {
                     Diagnostics.InvalidOptions, Diagnostics.SourceUnresolved, Diagnostics.SourceTooLarge,
                     Diagnostics.EncodeFailed, Diagnostics.VariantConflict, Diagnostics.VariantPathCollision,
                 })
        {
            Assert.Contains(HelpFor(code), Diagnostics.Format(code, "x"));
            Assert.StartsWith($"warning {code}: ", Diagnostics.FormatAs("warning", code, "x"));
            Assert.Contains(HelpFor(code), new ImageDiagnosticException(code, "x").Message);
        }
    }

    [Fact]
    public async Task Bevel131_in_dev_is_a_warning_with_help_and_a_plain_img()
    {
        var log = new ListLogger();
        await using var sp = Services(log, export: false);
        var html = await Render(sp, "/pics/missing.jpg");
        Assert.StartsWith("<img src=\"/pics/missing.jpg\"", html);
        var m = Assert.Single(log.Messages, x => x.Contains("BEVEL131"));
        Assert.StartsWith("warning BEVEL131:", m);
        Assert.Contains(HelpFor("BEVEL131"), m);
    }

    [Fact]
    public async Task Bevel132_over_the_pixel_limit_logs_a_warning_with_help_and_serves_the_original()
    {
        var log = new ListLogger();
        await using var sp = Services(log, export: true, o => o.MaxSourcePixels = 1000);
        var html = await Render(sp, "/pics/baseline.jpg");
        Assert.DoesNotContain("<picture", html);
        Assert.Contains("src=\"/pics/baseline.jpg\"", html);
        var m = Assert.Single(log.Messages, x => x.Contains("BEVEL132"));
        Assert.StartsWith("warning BEVEL132:", m);
        Assert.Contains(HelpFor("BEVEL132"), m);
        Assert.Empty(sp.GetRequiredService<ImageRequirementCollector>().Snapshot());
    }

    [Fact]
    public async Task Bevel133_on_a_corrupt_image_logs_a_warning_with_help_and_serves_the_original()
    {
        var log = new ListLogger();
        await using var sp = Services(log, export: true);
        var html = await Render(sp, "/pics/corrupt.jpg"); // must not throw
        Assert.DoesNotContain("<picture", html);
        var m = Assert.Single(log.Messages, x => x.Contains("BEVEL133"));
        Assert.StartsWith("warning BEVEL133:", m);
        Assert.Contains(HelpFor("BEVEL133"), m);
    }

    [Theory]
    [InlineData(true, "BEVEL132")]
    [InlineData(false, "BEVEL133")]
    public async Task Encode_stage_pass_through_is_logged_once_with_its_code_and_help(bool tooLarge, string code)
    {
        var log = new ListLogger();
        var reason = tooLarge ? PassThroughReason.TooLarge : PassThroughReason.Unreadable;
        await using var sp = Services(log, export: true, encoder: new EncodeStagePassThrough(reason));
        var html = await Render(sp, "/pics/baseline.jpg");
        Assert.DoesNotContain("<picture", html);
        Assert.Contains("src=\"/pics/baseline.jpg\"", html);
        var m = Assert.Single(log.Messages, x => x.Contains(code));
        Assert.StartsWith($"warning {code}: ", m);
        Assert.Contains(HelpFor(code), m);
        Assert.Contains("encode stage said no.", m);
        Assert.Empty(sp.GetRequiredService<ImageRequirementCollector>().Snapshot());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task One_width_failing_at_encode_stage_drops_all_variants_and_records_nothing(bool export)
    {
        var log = new ListLogger();
        await using var sp = Services(log, export, encoder: new KeepFirstFailSecond());
        var html = await Render(sp, "/pics/baseline.jpg"); // widths 480 (kept) then 640 (fails)
        Assert.DoesNotContain("<picture", html);
        Assert.DoesNotContain("srcset", html);
        Assert.Empty(sp.GetRequiredService<ImageRequirementCollector>().Snapshot());
        Assert.Equal(0, sp.GetRequiredService<DevVariantRegistry>().Count);
        Assert.Single(log.Messages, m => m.Contains("BEVEL133"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Collected_or_registered_variants_always_equal_what_the_pages_reference(bool export)
    {
        var encoder = new KeepFirstFailSecond();
        var log = new ListLogger();
        await using var sp = Services(log, export, encoder: encoder);

        // Page 1: the encoder is healthy for every width except the failing second one only while FailAll is off.
        encoder.FailAll = false;
        var ok = await Render(sp, "/pics/baseline.jpg", quality: 80); // 480 kept, 640 fails -> plain
        // Page 2: a different spec, every width fails.
        encoder.FailAll = true;
        var bad = await Render(sp, "/pics/baseline.jpg", quality: 50);
        Assert.DoesNotContain("srcset", ok);
        Assert.DoesNotContain("srcset", bad);
        Assert.Empty(sp.GetRequiredService<ImageRequirementCollector>().Snapshot());
        Assert.Equal(0, sp.GetRequiredService<DevVariantRegistry>().Count);
    }

    [Fact]
    public async Task A_page_that_succeeds_keeps_its_variants_when_another_render_of_the_same_image_fails()
    {
        var encoder = new KeepFirstFailSecond();
        await using var sp = Services(new ListLogger(), export: true, encoder: encoder);
        encoder.FailAbove = int.MaxValue; // healthy: widths 480 and 640 are kept
        var good = await Render(sp, "/pics/baseline.jpg", widths: [480]);
        encoder.FailAll = true;
        var bad = await Render(sp, "/pics/baseline.jpg", widths: [320]); // new spec, fails -> plain img

        var srcset = System.Text.RegularExpressions.Regex.Match(good, "srcset=\"([^\"]+)\"").Groups[1].Value;
        var urls = srcset.Split(',').Select(c => c.Trim().Split(' ')[0].TrimStart('/')).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(2, urls.Length);
        Assert.DoesNotContain("srcset", bad);
        var collected = sp.GetRequiredService<ImageRequirementCollector>().Snapshot().Select(e => e.Key).ToArray();
        Assert.Equal(urls, collected); // exactly what some page references, nothing more
    }

    [Fact]
    public void Bevel134_conflicting_variant_path_message_has_help()
    {
        var c = new ImageRequirementCollector(() => true);
        c.Record("a.480w.abcdef01.webp", "/c/a", "k1");
        var ex = Assert.Throws<ImageDiagnosticException>(() => c.Record("a.480w.abcdef01.webp", "/c/b", "k2"));
        Assert.Equal("BEVEL134", ex.Code);
        Assert.StartsWith("error BEVEL134:", ex.Message);
        Assert.Contains(HelpFor("BEVEL134"), ex.Message);
    }

    [Theory]
    [InlineData(true)] // collides with a route
    [InlineData(false)] // collides with an asset file
    public async Task Bevel135_variant_path_collision_message_has_help(bool route)
    {
        // Real export: core detects the collision, the Images callback translates it, core's exception is the inner one.
        using var harness = new ExportIntegrationTests();
        var ex = await harness.ProvokeBevel135Async(route);
        Assert.Equal("BEVEL135", ex.Code);
        Assert.StartsWith("error BEVEL135:", ex.Message);
        Assert.Contains(HelpFor("BEVEL135"), ex.Message);
        Assert.IsType<BevelExportCollisionException>(ex.InnerException);
    }
}
