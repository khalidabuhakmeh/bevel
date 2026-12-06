using Bevel.Images.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Bevel.Images.Tests;

/// <summary>The public <see cref="IBevelImages" /> service: scoping, recording, failure modes and dark pairs.</summary>
public sealed class PublicApiTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-imgapi-" + Guid.NewGuid().ToString("N"));
    private readonly string _web;
    private readonly List<string> _log = [];

    public PublicApiTests()
    {
        _web = Path.Combine(_root, "wwwroot");
        Directory.CreateDirectory(Path.Combine(_web, "pics"));
        var fixtures = Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images");
        File.Copy(Path.Combine(fixtures, "baseline.jpg"), Path.Combine(_web, "pics", "baseline.jpg"));
        File.Copy(Path.Combine(fixtures, "alpha.png"), Path.Combine(_web, "pics", "baseline-dark.png"));
        File.WriteAllText(Path.Combine(_web, "pics", "logo.svg"), "<svg width=\"10\" height=\"5\"/>");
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

    private (ServiceProvider Root, IServiceScope Scope, IBevelImages Images, object? Run) Start(bool export, bool withRun = true)
    {
        var s = new ServiceCollection();
        s.AddLogging(b => b.AddProvider(new ListLogger(_log)));
        s.Configure<BevelOptions>(_ => { });
        s.AddSingleton<ISiteLinks>(new Links());
        s.AddSingleton<IWebHostEnvironment>(new Env(_root, _web));
        s.AddBevelImages();
        var root = s.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var scope = root.CreateScope();
        object? run = null;
        if (export)
        {
            run = withRun ? new object() : null;
            scope.ServiceProvider.GetRequiredService<BevelExportState>()
                .Activate(new Dictionary<BevelEndpointRegistration, HashSet<string>>(), run: run);
        }

        return (root, scope, scope.ServiceProvider.GetRequiredService<IBevelImages>(), run);
    }

    [Fact]
    public async Task Preparing_in_an_export_scope_records_exactly_the_variants_it_returns()
    {
        var (root, scope, images, run) = Start(export: true);
        using var _r = root;
        using var _s = scope;
        var r = await images.PrepareAsync(new BevelImageRequest("/pics/baseline.jpg"), TestContext.Current.CancellationToken);
        Assert.True(r.IsOptimized);
        Assert.Equal("image/webp", r.Type);
        Assert.Equal((640, 480), (r.Width, r.Height));
        Assert.Equal("/pics/baseline.jpg", r.Src);
        Assert.Null(r.Dark);
        var recorded = root.GetRequiredService<ImageRequirementCollector>().Snapshot(run).Select(e => "/" + e.Key).Order();
        Assert.Equal(recorded, r.Variants.Select(v => v.Url).Order());
        Assert.Equal(string.Join(", ", r.Variants.Select(v => $"{v.Url} {v.Width}w")), r.SrcSet);
    }

    [Fact]
    public async Task Warn_returns_a_passthrough_for_a_missing_file_and_logs_BEVEL131()
    {
        var (root, scope, images, run) = Start(export: true);
        using var _r = root;
        using var _s = scope;
        var r = await images.PrepareAsync(new BevelImageRequest("/pics/missing.jpg"), TestContext.Current.CancellationToken);
        Assert.False(r.IsOptimized);
        Assert.Null(r.SrcSet);
        Assert.Null(r.Type);
        Assert.Empty(r.Variants);
        Assert.Equal("/pics/missing.jpg", r.Src);
        Assert.Single(_log, static m => m.StartsWith("warning BEVEL131:", StringComparison.Ordinal));
        Assert.Empty(root.GetRequiredService<ImageRequirementCollector>().Snapshot(run));
    }

    [Fact]
    public async Task Throw_fails_during_export_only()
    {
        var request = new BevelImageRequest("/pics/missing.jpg") { OnUnresolved = BevelImageFailureMode.Throw };
        var ct = TestContext.Current.CancellationToken;
        var (root, scope, images, _) = Start(export: true);
        using (root) using (scope)
            Assert.Equal("BEVEL131", (await Assert.ThrowsAsync<ImageDiagnosticException>(async () => await images.PrepareAsync(request, ct))).Code);

        var (root2, scope2, images2, _) = Start(export: false);
        using (root2) using (scope2)
            Assert.False((await images2.PrepareAsync(request, ct)).IsOptimized);
    }

    [Fact]
    public async Task A_dark_request_returns_Dark_with_its_own_srcset()
    {
        var (root, scope, images, run) = Start(export: true);
        using var _r = root;
        using var _s = scope;
        var r = await images.PrepareAsync(new BevelImageRequest("/pics/baseline.jpg") { DarkSrc = "/pics/baseline-dark.png", Widths = [100] },
            TestContext.Current.CancellationToken);
        Assert.NotNull(r.Dark);
        Assert.Equal("/pics/baseline-dark.png", r.Dark.Src);
        Assert.True(r.Dark.IsOptimized);
        Assert.NotEqual(r.SrcSet, r.Dark.SrcSet);
        Assert.Contains("baseline-dark.100w.", r.Dark.SrcSet, StringComparison.Ordinal);
        Assert.Null(r.Dark.Dark);
        Assert.Equal(r.Variants.Count + r.Dark.Variants.Count, root.GetRequiredService<ImageRequirementCollector>().Snapshot(run).Count);
    }

    [Fact]
    public async Task An_svg_is_served_as_is_with_its_size()
    {
        var (root, scope, images, _) = Start(export: true);
        using var _r = root;
        using var _s = scope;
        var r = await images.PrepareAsync(new BevelImageRequest("/pics/logo.svg"), TestContext.Current.CancellationToken);
        Assert.False(r.IsOptimized);
        Assert.Equal((10, 5), (r.Width, r.Height));
    }

    [Fact]
    public async Task An_export_scope_without_a_run_throws_a_clear_InvalidOperationException()
    {
        var (root, scope, images, _) = Start(export: true, withRun: false);
        using var _r = root;
        using var _s = scope;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await images.PrepareAsync(new BevelImageRequest("/pics/baseline.jpg"), TestContext.Current.CancellationToken));
        Assert.Contains("IBevelImages", ex.Message, StringComparison.Ordinal);
        Assert.Equal(0, root.GetRequiredService<ImageRequirementCollector>().TotalCount);
    }

    [Fact]
    public void IBevelImages_is_scoped_and_cannot_be_resolved_from_the_root_when_scopes_are_validated()
    {
        var (root, scope, images, _) = Start(export: false);
        using var _r = root;
        using var _s = scope;
        Assert.Same(images, scope.ServiceProvider.GetRequiredService<IBevelImages>());
        Assert.NotSame(images, root.CreateScope().ServiceProvider.GetRequiredService<IBevelImages>());
        Assert.Throws<InvalidOperationException>(() => root.GetRequiredService<IBevelImages>());
    }

    [Fact]
    public async Task RewriteHtmlAsync_is_not_implemented_yet()
    {
        var (root, scope, images, _) = Start(export: false);
        using var _r = root;
        using var _s = scope;
        await Assert.ThrowsAsync<NotImplementedException>(async () => await images.RewriteHtmlAsync("<p/>", new BevelHtmlRewriteOptions { Sizes = "50vw", Theme = BevelImageTheme.Attribute }));
    }
}
