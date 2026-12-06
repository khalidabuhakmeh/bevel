using System.Diagnostics;
using Bevel.Images.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Bevel.Images.Tests;

/// <summary>Widths limits, live request scopes during an export, PathBase stripping, writer scaling and probe boundaries.</summary>
public sealed class Round2Tests : IDisposable
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-r2-" + Guid.NewGuid().ToString("N"));
    private readonly string _web;
    private readonly List<string> _log = [];

    public Round2Tests()
    {
        _web = Path.Combine(_root, "wwwroot");
        Directory.CreateDirectory(Path.Combine(_web, "pics"));
        Directory.CreateDirectory(Path.Combine(_web, "sub", "pics"));
        var fixtures = Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images");
        File.Copy(Path.Combine(fixtures, "baseline.jpg"), Path.Combine(_web, "pics", "baseline.jpg"));
        File.Copy(Path.Combine(fixtures, "alpha.png"), Path.Combine(_web, "pics", "alpha.png"));
        File.Copy(Path.Combine(fixtures, "baseline.jpg"), Path.Combine(_web, "sub", "pics", "only-in-sub.jpg"));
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

    private ServiceProvider Build(string pathBase = "", Action<BevelImagesOptions>? configure = null)
    {
        var s = new ServiceCollection();
        s.AddLogging(b => b.AddProvider(new ListLogger(_log)));
        s.Configure<BevelOptions>(o => o.PathBase = pathBase);
        s.AddSingleton<ISiteLinks>(new Links());
        s.AddSingleton<IWebHostEnvironment>(new Env(_root, _web));
        s.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
        s.AddBevelImages(configure);
        return s.BuildServiceProvider();
    }

    private static ResponsiveImagePreparer Prep(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<ResponsiveImagePreparer>();

    // 1. Widths limits

    [Fact]
    public async Task The_public_request_rejects_too_many_or_too_large_widths()
    {
        using var root = Build();
        using var scope = root.CreateScope();
        var images = scope.ServiceProvider.GetRequiredService<IBevelImages>();
        var many = Enumerable.Range(1, ImageLimits.MaxWidths + 1).Select(static i => i * 10).ToArray();
        await Assert.ThrowsAsync<ImageDiagnosticException>(async () =>
            await images.PrepareAsync(new BevelImageRequest("/pics/baseline.jpg") { Widths = many }, Ct));
        await Assert.ThrowsAsync<ImageDiagnosticException>(async () =>
            await images.PrepareAsync(new BevelImageRequest("/pics/baseline.jpg") { Widths = [ImageLimits.MaxWidth + 1] }, Ct));
        await Assert.ThrowsAsync<ImageDiagnosticException>(async () =>
            await images.PrepareAsync(new BevelImageRequest("/pics/baseline.jpg") { Widths = [0] }, Ct));
        // Duplicates count once; the limit itself is allowed.
        var ok = await images.PrepareAsync(new BevelImageRequest("/pics/baseline.jpg")
            { Widths = [.. Enumerable.Range(1, ImageLimits.MaxWidths).Select(static i => i * 10), 10, 10] }, Ct);
        Assert.True(ok.IsOptimized);
    }

    [Theory]
    [InlineData("1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17")]
    [InlineData("99999")]
    [InlineData("0")]
    public async Task A_marker_with_out_of_bounds_widths_is_malformed_and_kept(string widths)
    {
        using var root = Build();
        using var scope = root.CreateScope();
        var html = $"<img data-bevel-image data-bevel-widths=\"{widths}\" src=\"/pics/baseline.jpg\" alt=\"\">";
        var result = await scope.ServiceProvider.GetRequiredService<IBevelImages>().RewriteHtmlAsync(html, cancellationToken: Ct);
        Assert.DoesNotContain("<picture", result);
        Assert.Contains(_log, static m => m.Contains("BEVEL136", StringComparison.Ordinal));
        Assert.Equal(0, root.GetRequiredService<DevVariantRegistry>().Count);
    }

    [Fact]
    public async Task A_marker_with_a_huge_widths_attribute_is_rejected_without_parsing_it()
    {
        using var root = Build();
        using var scope = root.CreateScope();
        var widths = string.Join(',', Enumerable.Range(1, 20000));
        var html = $"<img data-bevel-image data-bevel-widths=\"{widths}\" src=\"/pics/baseline.jpg\" alt=\"\">";
        var result = await scope.ServiceProvider.GetRequiredService<IBevelImages>().RewriteHtmlAsync(html, cancellationToken: Ct);
        Assert.DoesNotContain("<picture", result);
        Assert.Contains(_log, static m => m.Contains("BEVEL136", StringComparison.Ordinal) && m.Contains("longer than"));
        Assert.Equal(0, root.GetRequiredService<DevVariantRegistry>().Count);
    }

    // 2. Live request during export

    [Fact]
    public async Task A_live_request_scope_registers_dev_variants_while_an_export_runs_but_other_scopes_throw()
    {
        using var root = Build();
        using var running = root.GetRequiredService<BevelExportProgress>().Begin();
        using (var request = root.CreateScope())
        {
            var http = new DefaultHttpContext { RequestServices = request.ServiceProvider };
            root.GetRequiredService<IHttpContextAccessor>().HttpContext = http;
            var r = await request.ServiceProvider.GetRequiredService<IBevelImages>()
                .PrepareAsync(new BevelImageRequest("/pics/baseline.jpg"), Ct);
            Assert.True(r.IsOptimized);
            Assert.True(root.GetRequiredService<DevVariantRegistry>().Count > 0);
            Assert.Equal(0, root.GetRequiredService<ImageRequirementCollector>().TotalCount);

            // A different scope while that request is current (captured or unrelated) is still refused.
            using var other = root.CreateScope();
            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await other.ServiceProvider.GetRequiredService<IBevelImages>().PrepareAsync(new BevelImageRequest("/pics/baseline.jpg"), Ct));
        }

        root.GetRequiredService<IHttpContextAccessor>().HttpContext = null;
    }

    // 3. PathBase

    [Fact]
    public async Task A_request_PathBase_is_stripped_from_an_already_prefixed_src()
    {
        using var root = Build();
        using var scope = root.CreateScope();
        root.GetRequiredService<IHttpContextAccessor>().HttpContext =
            new DefaultHttpContext { RequestServices = scope.ServiceProvider, Request = { PathBase = "/sub2" } };
        try
        {
            var r = await Prep(scope).PrepareAsync(new PrepareRequest("/sub2/pics/baseline.jpg"), Ct);
            Assert.NotEmpty(r.Variants);
            Assert.DoesNotContain(_log, static m => m.Contains("BEVEL131", StringComparison.Ordinal));
        }
        finally { root.GetRequiredService<IHttpContextAccessor>().HttpContext = null; }
    }

    [Fact]
    public async Task A_configured_PathBase_is_stripped_once_in_an_export_scope()
    {
        using var root = Build("/repo");
        using var scope = root.CreateScope();
        var run = new object();
        scope.ServiceProvider.GetRequiredService<BevelExportState>()
            .Activate(new Dictionary<BevelEndpointRegistration, HashSet<string>>(), run: run);
        var r = await Prep(scope).PrepareAsync(new PrepareRequest("/repo/pics/baseline.jpg"), Ct);
        Assert.NotEmpty(r.Variants);
        Assert.All(root.GetRequiredService<ImageRequirementCollector>().Snapshot(run), e => Assert.StartsWith("pics/", e.Key));
    }

    [Fact]
    public async Task A_real_folder_named_like_the_base_is_used_only_when_the_stripped_path_is_not_served()
    {
        using var root = Build("/sub");
        using var scope = root.CreateScope();
        // wwwroot/sub/pics/only-in-sub.jpg exists, wwwroot/pics/only-in-sub.jpg does not: the literal path is used.
        var literal = await Prep(scope).PrepareAsync(new PrepareRequest("/sub/pics/only-in-sub.jpg"), Ct);
        Assert.NotEmpty(literal.Variants);
        Assert.Contains("/sub/pics/only-in-sub.jpg", literal.FallbackSrc);
        // Both could match: the stripped one wins, and it is stripped only once (/sub/sub/... is not turned into /...).
        var stripped = await Prep(scope).PrepareAsync(new PrepareRequest("/sub/pics/baseline.jpg"), Ct);
        Assert.Equal("/pics/baseline.jpg", stripped.FallbackSrc);
        var twice = await Prep(scope).PrepareAsync(new PrepareRequest("/sub/sub/pics/baseline.jpg"), Ct);
        Assert.Empty(twice.Variants);
    }

    // 4. Writer scaling

    [Fact]
    public void Many_attributes_are_written_in_order_in_linear_time()
    {
        var image = new BevelPreparedImage("/a.png", null, null, null, "100vw", null, null);
        var attrs = new List<KeyValuePair<string, object?>>();
        for (var i = 0; i < 5000; i++) attrs.Add(new($"data-a{i}", i));
        attrs.Add(new("DATA-A0", "replaced")); // same name (case-insensitive) replaces in place
        attrs.Add(new("data-a1", false)); // removes
        var sw = Stopwatch.StartNew();
        var html = ImageMarkupWriter.Write(image, "", attrs);
        sw.Stop();
        Assert.True(sw.ElapsedMilliseconds < 2000, $"took {sw.ElapsedMilliseconds}ms");
        Assert.StartsWith("<img src=\"/a.png\" alt=\"\" loading=\"lazy\" decoding=\"async\" data-a0=\"replaced\" data-a2=\"2\"", html);
        Assert.DoesNotContain("data-a1=", html);
        Assert.EndsWith("data-a4999=\"4999\" />", html);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "data-a2="));
    }

    // Non-blocking: probes

    [Fact]
    public async Task An_over_limit_png_keeps_its_size_and_warns()
    {
        using var root = Build(configure: o => o.MaxSourcePixels = 10);
        using var scope = root.CreateScope();
        var r = await Prep(scope).PrepareAsync(new PrepareRequest("/pics/alpha.png"), Ct);
        Assert.Empty(r.Variants);
        Assert.Contains(_log, static m => m.StartsWith("warning BEVEL132:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(100, true)] // root tag ends before the 64 KB head
    [InlineData(10, false)] // root tag starts just before the boundary and is cut off
    public void An_svg_root_tag_is_read_only_when_it_lies_within_the_first_64_KB(int tagStartsBefore, bool found)
    {
        var tag = "<svg width=\"30\" height=\"20\" xmlns=\"http://www.w3.org/2000/svg\"/>";
        var head = "<!--" + new string('x', 64 * 1024 - tagStartsBefore - 4) + "-->"; // the comment is part of the 64 KB
        var path = Path.Combine(_root, "b.svg");
        File.WriteAllText(path, head.Substring(0, 64 * 1024 - tagStartsBefore) + tag);
        // head is exactly (64 KB - tagStartsBefore) bytes, so the tag starts tagStartsBefore bytes before the boundary.
        Assert.Equal(found ? (30, 20) : null, SvgDimensions.TryRead(path));
    }
}
