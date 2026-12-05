using Bevel.Images.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.Images.Tests;

/// <summary>
/// Content supplies the URL on the Markdown path. None of these site-rooted URLs may throw there: each ends as a silent
/// pass-through or a BEVEL131 warning with a null result. The names are chosen so the tests pass on every OS (a name that
/// is only invalid on Windows is simply "not found" elsewhere).
/// </summary>
public sealed class MalformedPathTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-imgbad-" + Guid.NewGuid().ToString("N"));
    private readonly string _web;
    private readonly string _posts;
    private readonly List<string> _log = [];

    public MalformedPathTests()
    {
        _web = Path.Combine(_root, "wwwroot");
        _posts = Path.Combine(_root, "Data", "Posts");
        Directory.CreateDirectory(Path.Combine(_web, "pics"));
        Directory.CreateDirectory(Path.Combine(_posts, "a"));
        var fixtures = Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images");
        File.Copy(Path.Combine(fixtures, "baseline.jpg"), Path.Combine(_web, "pics", "baseline.jpg"));
        File.Copy(Path.Combine(fixtures, "baseline.jpg"), Path.Combine(_posts, "a", "hero.jpg"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    public static TheoryData<string> Urls() => new()
    {
        // path-length limits
        "/" + new string('a', 5000) + ".jpg",
        "/pics/" + new string('a', 300) + ".jpg",
        "/pics/" + string.Join("/", Enumerable.Repeat("seg", 2000)) + ".jpg",
        // characters invalid in Windows file names, raw and percent-encoded
        "/pics/a<b.jpg", "/pics/a>b.jpg", "/pics/a|b.jpg", "/pics/a\"b.jpg", "/pics/a*b.jpg",
        "/pics/a%3Cb.jpg", "/pics/a%3Eb.jpg", "/pics/a%7Cb.jpg", "/pics/a%22b.jpg", "/pics/a%2Ab.jpg", "/pics/a%3Fb.jpg",
        "/pics/baseline.jpg.", "/pics/baseline.jpg%20", "/pics/baseline.jpg%2E", "/pics/ baseline.jpg",
        "/pics/con.jpg", "/pics/nul.png", "/pics/COM1.jpg", "/pics/aux", "/pics/LPT9.jpg", "/pics/prn.jpg",
        "/posts/a/hero.jpg.", "/posts/a/hero.jpg%20", "/posts/a/con.jpg",
        // directories
        "/posts/a/", "/posts/a", "/posts", "/pics", "/pics/",
        // malformed or hostile percent-encoding
        "/pics/%", "/pics/%zz", "/pics/%e0%a4", "/pics/%c0%af", "/pics/%00.jpg", "/pics/a%00b.jpg", "/pics/%01.jpg",
        "/pics/%0a.jpg", "/pics/%0d%0a.jpg", "/pics/%7f.jpg", "/pics/%ff%fe.jpg", "/pics/%2f%2f.jpg", "/pics/%5c.jpg", "/pics/%3a.jpg",
        "/pics/\ud800.jpg", "/pics/\u0000.jpg", "/pics/a\tb.jpg",
        // only dots and slashes
        "/.", "/..", "/...", "/./", "/../", "/../..", "/./.", "/..//..", "/%2e", "/%2e%2e", "/%2e%2e/%2e%2e", "/..%2f..", "/.../", "/....//",
        // odd but site-rooted
        "/", "/ ", "/%20", "/?", "/#", "/pics?x.jpg", "/pics/baseline.jpg?v=1#frag",
    };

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

    private ServiceProvider Services(bool export, string pathBase = "")
    {
        var s = new ServiceCollection();
        s.AddLogging(b => b.AddProvider(new ListLogger(_log)));
        s.Configure<BevelOptions>(o =>
        {
            o.PathBase = pathBase;
            o.AssetFolders.Add(new BevelAssetFolder(_posts, "/posts", "**/*.jpg"));
        });
        s.AddSingleton<ISiteLinks>(new Links());
        s.AddSingleton<IWebHostEnvironment>(new Env(_root, _web));
        s.AddBevelImages();
        var sp = s.BuildServiceProvider();
        return sp;
    }

    [Theory]
    [MemberData(nameof(Urls))]
    public void The_real_resolver_never_throws_for_a_content_url(string url)
    {
        using var sp = Services(export: true);
        var r = sp.GetRequiredService<ImageSourceResolver>().TryResolve(url);
        if (r.Success)
        {
            // Only the real, servable image may resolve (query and fragment are stripped, not honoured).
            Assert.True(File.Exists(r.Source!.PhysicalPath));
            Assert.Equal("baseline.jpg", Path.GetFileName(r.Source.PhysicalPath));
        }
        else
        {
            Assert.StartsWith("error BEVEL131:", r.Error);
        }
    }

    [Theory]
    [MemberData(nameof(Urls))]
    public async Task The_markdown_seam_never_throws_and_ends_silent_or_with_a_BEVEL131_warning(string url)
    {
        using var sp = Services(export: true);
        using var scope = sp.CreateScope();
        scope.ServiceProvider.GetRequiredService<BevelExportState>()
            .Activate(new Dictionary<BevelEndpointRegistration, HashSet<string>>(), run: new object());
        var seam = scope.ServiceProvider.GetRequiredService<IBevelResponsiveImages>();

        var result = await seam.PrepareAsync(new BevelResponsiveImageRequest(url, null), TestContext.Current.CancellationToken);

        var resolves = sp.GetRequiredService<ImageSourceResolver>().TryResolve(url).Success;
        if (resolves)
        {
            Assert.NotNull(result); // the one URL that really is the image
        }
        else
        {
            Assert.Null(result);
            Assert.All(_log, m => Assert.StartsWith("warning BEVEL131:", m)); // silent, or only BEVEL131 warnings
        }

        Assert.Equal(resolves ? 2 : 0, sp.GetRequiredService<ImageRequirementCollector>().TotalCount);
    }

    [Theory]
    [MemberData(nameof(Urls))]
    public async Task The_component_path_ends_in_a_BEVEL131_diagnostic_not_a_crash(string url)
    {
        using var sp = Services(export: true);
        using var scope = sp.CreateScope();
        scope.ServiceProvider.GetRequiredService<BevelExportState>()
            .Activate(new Dictionary<BevelEndpointRegistration, HashSet<string>>(), run: new object());
        var preparer = scope.ServiceProvider.GetRequiredService<ResponsiveImagePreparer>();
        var resolves = sp.GetRequiredService<ImageSourceResolver>().TryResolve(url).Success;

        if (resolves)
        {
            Assert.NotEmpty((await preparer.PrepareAsync(new PrepareRequest(url), TestContext.Current.CancellationToken)).Variants);
        }
        else
        {
            var ex = await Assert.ThrowsAsync<ImageDiagnosticException>(async () =>
                await preparer.PrepareAsync(new PrepareRequest(url), TestContext.Current.CancellationToken));
            Assert.Equal("BEVEL131", ex.Code);
        }
    }

    [Fact]
    public async Task Dev_mode_markdown_path_also_warns_instead_of_throwing()
    {
        using var sp = Services(export: false);
        using var scope = sp.CreateScope();
        var seam = scope.ServiceProvider.GetRequiredService<IBevelResponsiveImages>();
        Assert.Null(await seam.PrepareAsync(new BevelResponsiveImageRequest("/posts/a", null), TestContext.Current.CancellationToken));
        Assert.Null(await seam.PrepareAsync(new BevelResponsiveImageRequest("/" + new string('a', 5000), null), TestContext.Current.CancellationToken));
        Assert.All(_log, m => Assert.StartsWith("warning BEVEL131:", m));
    }

    // ---- the source vanishing between the last cache call and the export summary read ----

    /// <summary>Real encoder; after encoding the full-size variant (the last candidate) it deletes the source file.</summary>
    private sealed class DeleteSourceAfterLastEncode(string path) : IImageEncoder
    {
        private readonly MeziantouImageEncoder _inner = new();
        public string EncoderVersion => _inner.EncoderVersion;

        public Task<ImageProbe> ProbeAsync(Stream source, string? fileName = null, CancellationToken cancellationToken = default) =>
            _inner.ProbeAsync(source, fileName, cancellationToken);

        public async Task<EncodeResult> EncodeAsync(Stream source, VariantSpec spec, Stream output, string? fileName = null,
            CancellationToken cancellationToken = default)
        {
            var r = await _inner.EncodeAsync(source, spec, output, fileName, cancellationToken);
            if (spec.Width == 640) File.Delete(path); // 640 is the source width, so this was the last cache call for the image
            return r;
        }
    }

    private (ServiceProvider Sp, IServiceScope Scope, object? Run) VanishingSource(bool export)
    {
        var s = new ServiceCollection();
        s.AddLogging(b => b.AddProvider(new ListLogger(_log)));
        s.Configure<BevelOptions>(_ => { });
        s.AddSingleton<ISiteLinks>(new Links());
        s.AddSingleton<IWebHostEnvironment>(new Env(_root, _web));
        s.AddSingleton<IImageEncoder>(new DeleteSourceAfterLastEncode(Path.Combine(_web, "pics", "baseline.jpg")));
        s.AddBevelImages();
        var sp = s.BuildServiceProvider();
        var scope = sp.CreateScope();
        object? run = null;
        if (export)
        {
            run = new object();
            scope.ServiceProvider.GetRequiredService<BevelExportState>()
                .Activate(new Dictionary<BevelEndpointRegistration, HashSet<string>>(), run: run);
        }

        return (sp, scope, run);
    }

    [Fact]
    public async Task Markdown_path_source_deleted_after_the_last_cache_call_warns_BEVEL133_returns_null_and_records_nothing()
    {
        var (sp, scope, run) = VanishingSource(export: true);
        using var _s = sp;
        using var _c = scope;
        var seam = scope.ServiceProvider.GetRequiredService<IBevelResponsiveImages>();

        var result = await seam.PrepareAsync(new BevelResponsiveImageRequest("/pics/baseline.jpg", null), TestContext.Current.CancellationToken);

        Assert.Null(result);
        Assert.False(File.Exists(Path.Combine(_web, "pics", "baseline.jpg"))); // the double really deleted it at that point
        var m = Assert.Single(_log);
        Assert.StartsWith("warning BEVEL133:", m);
        Assert.Contains("/bevel/reference/diagnostics/bevel133/", m);
        Assert.Equal(0, sp.GetRequiredService<ImageRequirementCollector>().TotalCount);
        Assert.Equal(0, sp.GetRequiredService<DevVariantRegistry>().Count);
        Assert.Empty(sp.GetRequiredService<ImageRequirementCollector>().Snapshot(run));
    }

    [Fact]
    public async Task Component_path_keeps_throwing_the_file_system_exception_for_the_same_situation()
    {
        var (sp, scope, _) = VanishingSource(export: true);
        using var _s = sp;
        using var _c = scope;
        var preparer = scope.ServiceProvider.GetRequiredService<ResponsiveImagePreparer>();

        // Today's behaviour, unchanged: the component (ThrowOnExport) does not swallow it.
        await Assert.ThrowsAsync<FileNotFoundException>(async () =>
            await preparer.PrepareAsync(new PrepareRequest("/pics/baseline.jpg"), TestContext.Current.CancellationToken));
        Assert.Equal(0, sp.GetRequiredService<ImageRequirementCollector>().TotalCount);
    }

    /// <summary>Stands in for platform-specific failures (Windows path-too-long, reserved names) that cannot be provoked on every OS.</summary>
    private sealed class ThrowingProvider(Exception toThrow) : IFileProvider
    {
        public IFileInfo GetFileInfo(string subpath) => throw toThrow;
        public IDirectoryContents GetDirectoryContents(string subpath) => throw toThrow;
        public Microsoft.Extensions.Primitives.IChangeToken Watch(string filter) => throw toThrow;
    }

    public static TheoryData<string> PlatformFailures() => new() { "path-too-long", "argument", "not-supported", "unauthorized" };

    [Theory]
    [MemberData(nameof(PlatformFailures))]
    public async Task A_platform_file_system_failure_while_resolving_is_a_BEVEL131_failure_on_both_paths(string kind)
    {
        Exception ex = kind switch
        {
            "path-too-long" => new PathTooLongException("too long"),
            "argument" => new ArgumentException("illegal characters"),
            "not-supported" => new NotSupportedException("colon"),
            _ => new UnauthorizedAccessException("denied"),
        };
        var s = new ServiceCollection();
        s.AddLogging(b => b.AddProvider(new ListLogger(_log)));
        s.Configure<BevelOptions>(_ => { });
        s.AddSingleton<ISiteLinks>(new Links());
        s.AddSingleton<IWebHostEnvironment>(new Env(_root, _web) { WebRootFileProvider = new ThrowingProvider(ex) });
        s.AddBevelImages();
        using var sp = s.BuildServiceProvider();
        using var scope = sp.CreateScope();

        var r = sp.GetRequiredService<ImageSourceResolver>().TryResolve("/pics/baseline.jpg");
        Assert.False(r.Success);
        Assert.StartsWith("error BEVEL131:", r.Error);
        Assert.Contains("/bevel/reference/diagnostics/bevel131/", r.Error);

        // Markdown path: warning and null. Component path: a proper BEVEL131 diagnostic in export.
        Assert.Null(await scope.ServiceProvider.GetRequiredService<IBevelResponsiveImages>()
            .PrepareAsync(new BevelResponsiveImageRequest("/pics/baseline.jpg", null), TestContext.Current.CancellationToken));
        Assert.Single(_log, m => m.StartsWith("warning BEVEL131:", StringComparison.Ordinal));
        scope.ServiceProvider.GetRequiredService<BevelExportState>()
            .Activate(new Dictionary<BevelEndpointRegistration, HashSet<string>>(), run: new object());
        var thrown = await Assert.ThrowsAsync<ImageDiagnosticException>(async () =>
            await scope.ServiceProvider.GetRequiredService<ResponsiveImagePreparer>()
                .PrepareAsync(new PrepareRequest("/pics/baseline.jpg"), TestContext.Current.CancellationToken));
        Assert.Equal("BEVEL131", thrown.Code);
    }
}
