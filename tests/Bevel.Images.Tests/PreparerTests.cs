using Bevel.Images.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Bevel.Images.Tests;

/// <summary>Direct tests of the shared <see cref="ResponsiveImagePreparer"/> (the component's behaviour is covered by the existing render tests).</summary>
public sealed class PreparerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-imgp-" + Guid.NewGuid().ToString("N"));
    private readonly string _web;
    private readonly List<string> _log = [];

    public PreparerTests()
    {
        _web = Path.Combine(_root, "wwwroot");
        Directory.CreateDirectory(Path.Combine(_web, "pics"));
        File.Copy(Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images", "baseline.jpg"), Path.Combine(_web, "pics", "baseline.jpg"));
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

    private (ServiceProvider Root, IServiceScope Scope, ResponsiveImagePreparer Preparer, object? Run) Start(bool export,
        Action<BevelImagesOptions>? configure = null, IImageEncoder? encoder = null)
    {
        var s = new ServiceCollection();
        s.AddLogging(b => b.AddProvider(new ListLogger(_log)));
        s.Configure<BevelOptions>(_ => { });
        s.AddSingleton<ISiteLinks>(new Links());
        s.AddSingleton<IWebHostEnvironment>(new Env(_root, _web));
        if (encoder is not null) s.AddSingleton(encoder);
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

        return (root, scope, scope.ServiceProvider.GetRequiredService<ResponsiveImagePreparer>(), run);
    }

    [Fact]
    public async Task Warn_policy_in_export_logs_a_BEVEL131_warning_and_does_not_throw()
    {
        var (root, scope, p, run) = Start(export: true);
        using var _r = root;
        using var _s = scope;
        var r = await p.PrepareAsync(new PrepareRequest("/pics/missing.jpg", Markdown: true, Unresolved: UnresolvedPolicy.Warn), TestContext.Current.CancellationToken);
        Assert.Empty(r.Variants);
        Assert.Equal("/pics/missing.jpg", r.FallbackSrc);
        Assert.Single(_log, m => m.StartsWith("warning BEVEL131:", StringComparison.Ordinal) && m.Contains("/bevel/reference/diagnostics/bevel131/"));
        Assert.Empty(root.GetRequiredService<ImageRequirementCollector>().Snapshot(run));
    }

    [Fact]
    public async Task ThrowOnExport_policy_still_throws_in_export_and_warns_in_dev()
    {
        var (root, scope, p, _) = Start(export: true);
        using (root) using (scope)
        {
            var ex = await Assert.ThrowsAsync<ImageDiagnosticException>(async () =>
                await p.PrepareAsync(new PrepareRequest("/pics/missing.jpg"), TestContext.Current.CancellationToken));
            Assert.Equal("BEVEL131", ex.Code);
        }

        var (root2, scope2, p2, _) = Start(export: false);
        using (root2) using (scope2)
        {
            var r = await p2.PrepareAsync(new PrepareRequest("/pics/missing.jpg"), TestContext.Current.CancellationToken);
            Assert.Empty(r.Variants);
        }
    }

    [Fact]
    public async Task Markdown_sizes_follow_the_documented_precedence()
    {
        var (root, scope, p, _) = Start(export: true, o =>
        {
            o.Sizes = "100vw";
            o.MarkdownSizes = "48rem";
            o.Rules.Add("/pics/rule/**", r => r.Sizes = "30vw");
        });
        using var _r = root;
        using var _s = scope;
        var ct = TestContext.Current.CancellationToken;

        Assert.Equal("100vw", (await p.PrepareAsync(new PrepareRequest("/pics/baseline.jpg"), ct)).Sizes);
        Assert.Equal("48rem", (await p.PrepareAsync(new PrepareRequest("/pics/baseline.jpg", Markdown: true, Unresolved: UnresolvedPolicy.Warn), ct)).Sizes);
        Assert.Equal("5vw", (await p.PrepareAsync(new PrepareRequest("/pics/baseline.jpg", SizesOverride: "5vw", Markdown: true, Unresolved: UnresolvedPolicy.Warn), ct)).Sizes);
    }

    [Fact]
    public async Task A_failing_second_width_records_nothing_in_export_and_registers_nothing_in_dev()
    {
        foreach (var export in new[] { true, false })
        {
            var (root, scope, p, run) = Start(export, encoder: new DiagnosticsTests.KeepFirstFailSecond());
            using (root) using (scope)
            {
                var r = await p.PrepareAsync(new PrepareRequest("/pics/baseline.jpg"), TestContext.Current.CancellationToken);
                Assert.Empty(r.Variants);
                Assert.Equal("", r.SrcSet);
                Assert.Equal((640, 480), (r.Width, r.Height)); // plain <img> still gets the intrinsic size
                Assert.Empty(root.GetRequiredService<ImageRequirementCollector>().Snapshot(run));
                Assert.Equal(0, root.GetRequiredService<DevVariantRegistry>().Count);
            }
        }

        Assert.Equal(2, _log.Count(m => m.StartsWith("warning BEVEL133:", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Kept_variants_are_recorded_under_the_scopes_run_and_match_the_srcset()
    {
        var (root, scope, p, run) = Start(export: true);
        using var _r = root;
        using var _s = scope;
        var r = await p.PrepareAsync(new PrepareRequest("/pics/baseline.jpg"), TestContext.Current.CancellationToken);
        var recorded = root.GetRequiredService<ImageRequirementCollector>().Snapshot(run).Select(e => "/" + e.Key).ToArray();
        Assert.Equal(recorded.Order(), r.Variants.Select(v => v.Url).Order());
        Assert.Equal(string.Join(", ", r.Variants.Select(v => $"{v.Url} {v.Width}w")), r.SrcSet);
        Assert.Empty(root.GetRequiredService<ImageRequirementCollector>().Snapshot()); // not the default run
    }

    [Fact]
    public async Task An_export_scope_without_a_run_throws_instead_of_recording_nowhere()
    {
        var (root, scope, p, _) = Start(export: false);
        using var _r = root;
        using var _s = scope;
        scope.ServiceProvider.GetRequiredService<BevelExportState>().Activate(new Dictionary<BevelEndpointRegistration, HashSet<string>>());
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await p.PrepareAsync(new PrepareRequest("/pics/baseline.jpg"), TestContext.Current.CancellationToken));
        Assert.Equal(0, root.GetRequiredService<ImageRequirementCollector>().TotalCount);
    }

    [Fact]
    public async Task During_an_export_a_scope_outside_the_run_throws_and_records_and_registers_nothing()
    {
        var (root, scope, p, _) = Start(export: false);
        using var _r = root;
        using var _s = scope;
        using var running = root.GetRequiredService<BevelExportProgress>().Begin();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await p.PrepareAsync(new PrepareRequest("/pics/baseline.jpg"), TestContext.Current.CancellationToken));
        Assert.Contains("not part of the running static export", ex.Message);
        // Through the public surface too, from a fresh unrelated scope.
        using var other = root.CreateScope();
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await other.ServiceProvider.GetRequiredService<IBevelImages>().PrepareAsync(new BevelImageRequest("/pics/baseline.jpg"),
                TestContext.Current.CancellationToken));
        Assert.Equal(0, root.GetRequiredService<ImageRequirementCollector>().TotalCount);
        Assert.Equal(0, root.GetRequiredService<DevVariantRegistry>().Count);
    }

    [Fact]
    public async Task During_an_export_a_scope_with_the_run_still_records()
    {
        var (root, scope, p, run) = Start(export: true);
        using var _r = root;
        using var _s = scope;
        using var running = root.GetRequiredService<BevelExportProgress>().Begin();
        var r = await p.PrepareAsync(new PrepareRequest("/pics/baseline.jpg"), TestContext.Current.CancellationToken);
        Assert.NotEmpty(r.Variants);
        Assert.NotEmpty(root.GetRequiredService<ImageRequirementCollector>().Snapshot(run));
    }

    [Fact]
    public async Task Without_an_export_a_request_scope_registers_dev_variants_and_ends_of_export_restore_that()
    {
        var (root, scope, p, _) = Start(export: false);
        using var _r = root;
        using var _s = scope;
        var progress = root.GetRequiredService<BevelExportProgress>();
        progress.Begin().Dispose(); // an export that finished leaves nothing behind
        Assert.False(progress.InProgress);
        var r = await p.PrepareAsync(new PrepareRequest("/pics/baseline.jpg"), TestContext.Current.CancellationToken);
        Assert.NotEmpty(r.Variants);
        Assert.True(root.GetRequiredService<DevVariantRegistry>().Count > 0);
        Assert.Equal(0, root.GetRequiredService<ImageRequirementCollector>().TotalCount);
    }

    // Passthrough images keep their intrinsic size.
    private static byte[] AnimatedGif()
    {
        byte[] frame = [0x21, 0xF9, 0x04, 0x00, 0x0A, 0x00, 0x00, 0x00, 0x2C, 0, 0, 0, 0, 3, 0, 2, 0, 0, 0x02, 0x03, 0x04, 0x00, 0xA0, 0x00];
        byte[] head = [.. "GIF89a"u8, 3, 0, 2, 0, 0x80, 0, 0, 0, 0, 0, 0xFF, 0xFF, 0xFF];
        return [.. head, .. frame, .. frame, 0x3B];
    }

    private void Put(string name, byte[] bytes) => File.WriteAllBytes(Path.Combine(_web, "pics", name), bytes);

    private async Task<PreparedImage> PrepareAsync(Func<ResponsiveImagePreparer, Task<PreparedImage>> act, Action<BevelImagesOptions>? configure = null)
    {
        var (root, scope, p, _) = Start(export: true, configure);
        using (root) using (scope) return await act(p);
    }

    [Fact]
    public async Task An_animated_gif_passes_through_with_its_intrinsic_size()
    {
        Put("anim.gif", AnimatedGif());
        var r = await PrepareAsync(p => p.PrepareAsync(new PrepareRequest("/pics/anim.gif"), TestContext.Current.CancellationToken).AsTask());
        Assert.Empty(r.Variants);
        Assert.Equal((3, 2), (r.Width, r.Height));
        Assert.DoesNotContain(_log, static m => m.Contains("BEVEL13", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_already_webp_source_passes_through_with_its_intrinsic_size()
    {
        var ct = TestContext.Current.CancellationToken;
        await using (var src = File.OpenRead(Path.Combine(_web, "pics", "baseline.jpg")))
        await using (var dst = File.Create(Path.Combine(_web, "pics", "already.webp")))
            Assert.True((await new MeziantouImageEncoder().EncodeAsync(src, new VariantSpec(320, 80, false), dst, "baseline.jpg", ct)).Encoded);
        var r = await PrepareAsync(p => p.PrepareAsync(new PrepareRequest("/pics/already.webp"), ct).AsTask());
        Assert.Empty(r.Variants);
        Assert.Equal((320, 240), (r.Width, r.Height));
    }

    [Fact]
    public async Task An_over_limit_source_keeps_its_size_and_still_warns()
    {
        var ct = TestContext.Current.CancellationToken;
        var r = await PrepareAsync(p => p.PrepareAsync(new PrepareRequest("/pics/baseline.jpg"), ct).AsTask(), o => o.MaxSourcePixels = 1000);
        Assert.Empty(r.Variants);
        Assert.Equal((640, 480), (r.Width, r.Height));
        Assert.Contains(_log, static m => m.StartsWith("warning BEVEL132:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_rule_skipped_raster_keeps_its_size()
    {
        var ct = TestContext.Current.CancellationToken;
        var r = await PrepareAsync(p => p.PrepareAsync(new PrepareRequest("/pics/baseline.jpg"), ct).AsTask(), o => o.Rules.Add("pics/**", x => x.Skip = true));
        Assert.Empty(r.Variants);
        Assert.Equal((640, 480), (r.Width, r.Height));
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"120\" height=\"60\"/>", 120, 60)]
    [InlineData("<?xml version=\"1.0\"?><!-- c --><svg viewBox=\"0 0 24 12\" xmlns=\"http://www.w3.org/2000/svg\"><path/></svg>", 24, 12)]
    [InlineData("<svg width='10.4px' height='20' viewBox='0 0 1 1'/>", 10, 20)]
    [InlineData("<svg width=\"100%\" height=\"100%\" viewBox=\"0,0,50,25\"/>", 50, 25)]
    public async Task An_svg_gets_dimensions_from_width_height_or_viewBox(string svg, int w, int h)
    {
        Put("v.svg", System.Text.Encoding.UTF8.GetBytes(svg));
        var r = await PrepareAsync(p => p.PrepareAsync(new PrepareRequest("/pics/v.svg"), TestContext.Current.CancellationToken).AsTask());
        Assert.Empty(r.Variants);
        Assert.Equal((w, h), (r.Width, r.Height));
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"/>")]
    [InlineData("<svg width=\"abc\" viewBox=\"0 0 x y\"")]
    [InlineData("<svg viewBox=\"0 0 0 0\"/>")]
    [InlineData("not an svg at all <svg")]
    public async Task A_malformed_or_unsized_svg_gets_no_dimensions_and_no_warning(string svg)
    {
        Put("bad.svg", System.Text.Encoding.UTF8.GetBytes(svg));
        var r = await PrepareAsync(p => p.PrepareAsync(new PrepareRequest("/pics/bad.svg"), TestContext.Current.CancellationToken).AsTask());
        Assert.Empty(r.Variants);
        Assert.Null(r.Width);
        Assert.Null(r.Height);
        Assert.Empty(_log);
    }

    [Fact]
    public async Task Passthrough_dimensions_are_probed_once_per_file_in_a_scope()
    {
        var ct = TestContext.Current.CancellationToken;
        var (root, scope, p, _) = Start(export: true, o => o.Rules.Add("pics/**", x => x.Skip = true));
        using (root) using (scope)
        {
            var a = await p.PrepareAsync(new PrepareRequest("/pics/baseline.jpg"), ct);
            var b = await p.PrepareAsync(new PrepareRequest("/pics/baseline.jpg?x=1"), ct);
            Assert.Equal((a.Width, a.Height), (b.Width, b.Height));
        }
    }
}
