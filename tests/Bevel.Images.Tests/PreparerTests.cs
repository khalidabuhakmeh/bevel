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
}
