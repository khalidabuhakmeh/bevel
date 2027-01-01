using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using Bevel.Images.Internal;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.Images.Tests;

public sealed class DevMiddlewareTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-imgdev-" + Guid.NewGuid().ToString("N"));
    private readonly string _web;
    private string Source => Path.Combine(_web, "pics", "baseline.jpg");

    public DevMiddlewareTests()
    {
        _web = Path.Combine(_root, "wwwroot");
        Directory.CreateDirectory(Path.Combine(_web, "pics"));
        File.Copy(FixturePath("baseline.jpg"), Source);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private static string FixturePath(string name)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "tests", "Fixtures", "Images"))) dir = Path.GetDirectoryName(dir);
        return Path.Combine(dir!, "tests", "Fixtures", "Images", name);
    }

    private sealed class FlakyEncoder : IImageEncoder
    {
        private readonly MeziantouImageEncoder _inner = new();
        public volatile bool Fail;
        public string EncoderVersion => _inner.EncoderVersion;

        public Task<ImageProbe> ProbeAsync(Stream source, string? fileName = null, CancellationToken cancellationToken = default) =>
            _inner.ProbeAsync(source, fileName, cancellationToken);

        public Task<EncodeResult> EncodeAsync(Stream source, VariantSpec spec, Stream output, string? fileName = null,
            CancellationToken cancellationToken = default) =>
            Fail ? throw new IOException("encoder exploded") : _inner.EncodeAsync(source, spec, output, fileName, cancellationToken);
    }

    private sealed class ListLogger : ILoggerProvider, ILogger
    {
        public List<string> Messages { get; } = [];

        /// <summary>A copy taken under the lock the writers use: host threads may still be logging while a test inspects the log.</summary>
        public string[] Snapshot()
        {
            lock (Messages) return [.. Messages];
        }

        public ILogger CreateLogger(string c) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel l) => true;
        public void Log<TState>(LogLevel l, EventId e, TState s, Exception? x, Func<TState, Exception?, string> f)
        {
            lock (Messages) Messages.Add(f(s, x));
        }

        public void Dispose() { }
    }

    private sealed class PrefixLinks(string prefix) : ISiteLinks
    {
        public string To(object item) => throw new NotSupportedException();
        public string To<TPage>(object itemOrRouteValues) where TPage : Microsoft.AspNetCore.Components.IComponent => throw new NotSupportedException();
        public string To<TPage>() where TPage : Microsoft.AspNetCore.Components.IComponent => throw new NotSupportedException();
        public string Asset(string path) => path.StartsWith('/') && !path.StartsWith("//") ? prefix + path : path;
    }

    private sealed record Started(IHost Host, HttpClient Client, FlakyEncoder Encoder, ListLogger Log) : IDisposable
    {
        public void Dispose() => Host.Dispose();

        public T Get<T>() where T : notnull => Host.Services.GetRequiredService<T>();
    }

    private async Task<Started> Start(string environment = "Development", bool export = false, string pathBase = "", bool usePathBase = false, bool prefixLinks = false, bool? isDevelopment = null)
    {
        var encoder = new FlakyEncoder();
        var log = new ListLogger();
        var host = await new HostBuilder().ConfigureWebHost(web =>
        {
            web.UseTestServer();
            web.UseEnvironment(environment);
            web.UseContentRoot(_root);
            web.UseWebRoot("wwwroot");
            web.ConfigureServices(s =>
            {
                s.AddSingleton<ILoggerProvider>(log);
                s.Configure<BevelOptions>(o => { o.PathBase = pathBase; o.ExportOnStart = export; o.IsDevelopment = isDevelopment; });
                s.AddSingleton<IImageEncoder>(encoder);
                s.AddBevelImages();
                if (prefixLinks) s.AddScoped<ISiteLinks>(_ => new PrefixLinks(pathBase));
            });
            web.Configure(app =>
            {
                if (usePathBase) app.UsePathBase(pathBase);
                app.Run(c => { c.Response.StatusCode = 418; return Task.CompletedTask; });
            });
        }).StartAsync(TestContext.Current.CancellationToken);
        return new Started(host, host.GetTestClient(), encoder, log);
    }

    /// <summary>Encodes and registers a 320w variant the way the component would; returns its URL path.</summary>
    private static async Task<(string Url, ImageVariantResult Result)> Register(Started s, string source, int width = 320, int quality = 80,
        OutputFormat format = OutputFormat.WebP)
    {
        var spec = new VariantSpec(width, quality, false, format);
        var r = await s.Get<ImageVariantCache>().GetOrCreateAsync(source, spec, TestContext.Current.CancellationToken);
        Assert.True(r.Kept);
        var rel = VariantPathBuilder.Build("/pics/baseline.jpg", width, r.Key!, format);
        s.Get<DevVariantRegistry>().Register(rel, source, spec, r.Key!, "/pics/baseline.jpg");
        return ("/" + rel, r);
    }

    [Fact]
    public async Task RegisteredVariantIsServed()
    {
        using var s = await Start();
        var (url, r) = await Register(s, Source);
        var get = await s.Client.GetAsync(url, TestContext.Current.CancellationToken);
        Assert.Equal(200, (int)get.StatusCode);
        Assert.Equal("image/webp", get.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-cache", get.Headers.CacheControl?.ToString());
        Assert.Equal(await File.ReadAllBytesAsync(r.Path!, TestContext.Current.CancellationToken),
            await get.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));

        var head = await s.Client.SendAsync(new HttpRequestMessage(HttpMethod.Head, url), TestContext.Current.CancellationToken);
        Assert.Equal(200, (int)head.StatusCode);
        Assert.Empty(await head.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        var post = await s.Client.PostAsync(url, null, TestContext.Current.CancellationToken);
        Assert.Equal(418, (int)post.StatusCode);
    }

    [Fact]
    public async Task RegisteredAvifVariantIsServedWithTheAvifContentType()
    {
        using var s = await Start();
        var (url, r) = await Register(s, Source, format: OutputFormat.Avif);
        Assert.EndsWith(".avif", url);
        var get = await s.Client.GetAsync(url, TestContext.Current.CancellationToken);
        Assert.Equal(200, (int)get.StatusCode);
        Assert.Equal("image/avif", get.Content.Headers.ContentType?.MediaType);
        Assert.Equal(await File.ReadAllBytesAsync(r.Path!, TestContext.Current.CancellationToken),
            await get.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));

        // The registered format decides: the same entry is not reachable under the other extension.
        var swapped = await s.Client.GetAsync(url[..^".avif".Length] + ".webp", TestContext.Current.CancellationToken);
        Assert.Equal(418, (int)swapped.StatusCode);
    }

    [Theory]
    [InlineData("/pics/baseline.320w.00000000.webp")] // looks like a variant, never registered
    [InlineData("/pics/baseline.99999w.abcdef12.webp")] // width in the URL is never honoured
    [InlineData("/pics/../pics/baseline.320w.abcdef12.webp")]
    [InlineData("/pics/baseline.jpg")]
    public async Task UnknownVariantLookingUrlsAreNotServed(string url)
    {
        using var s = await Start();
        await Register(s, Source);
        var before = s.Get<ImageVariantCache>().EncodeCount;
        var resp = await s.Client.GetAsync(url, TestContext.Current.CancellationToken);
        Assert.Equal(418, (int)resp.StatusCode); // fell through to the (terminal) application: nothing served
        Assert.Equal(before, s.Get<ImageVariantCache>().EncodeCount);
    }

    [Fact]
    public async Task OtherWidthOfRegisteredImageIsNotServed()
    {
        using var s = await Start();
        var (url, r) = await Register(s, Source);
        var other = VariantPathBuilder.Build("/pics/baseline.jpg", 100, r.Key!);
        var resp = await s.Client.GetAsync("/" + other, TestContext.Current.CancellationToken);
        Assert.Equal(418, (int)resp.StatusCode);
        Assert.NotEqual("image/webp", resp.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task DeletedCacheFileIsReEncoded()
    {
        using var s = await Start();
        var (url, r) = await Register(s, Source);
        File.Delete(r.Path!);
        var before = s.Get<ImageVariantCache>().EncodeCount;
        var resp = await s.Client.GetAsync(url, TestContext.Current.CancellationToken);
        Assert.Equal(200, (int)resp.StatusCode);
        Assert.True(File.Exists(r.Path!));
        Assert.Equal(before + 1, s.Get<ImageVariantCache>().EncodeCount);
    }

    [Fact]
    public async Task EncoderFailureRedirectsToTheOriginalAndLogsBevel133()
    {
        using var s = await Start(pathBase: "/repo", usePathBase: true);
        var (url, r) = await Register(s, Source);
        File.Delete(r.Path!);
        s.Encoder.Fail = true;
        // The attacker-controlled part of the request (query string) never reaches the redirect.
        var resp = await s.Client.GetAsync("/repo" + url + "?next=https://evil.example/", TestContext.Current.CancellationToken);
        Assert.Equal(302, (int)resp.StatusCode);
        Assert.Equal("/pics/baseline.jpg", resp.Headers.Location?.OriginalString);
        Assert.Contains(s.Log.Snapshot(), m => m.Contains("BEVEL133"));
    }

    [Fact]
    public async Task EncoderFailureDoesNotRedirectToAnotherOriginUnderAnUnsafePathBase()
    {
        // BevelPathBase permits a backslash after the leading slash; "/\\evil.example/..." is read by browsers as another origin.
        using var s = await Start(pathBase: "/\\evil.example", prefixLinks: true);
        var (url, r) = await Register(s, Source);
        File.Delete(r.Path!);
        s.Encoder.Fail = true;
        var resp = await s.Client.GetAsync(url, TestContext.Current.CancellationToken);
        // (the test client normalizes backslashes in request URIs, so the path base comes from options only)
        var location = resp.Headers.Location?.OriginalString;
        Assert.False(location is not null && (location.StartsWith("//") || location.StartsWith("/\\")), $"Unsafe redirect: {location}");
        Assert.Equal(404, (int)resp.StatusCode);
    }

    [Fact]
    public async Task DroppedLargerIs404()
    {
        using var s = await Start();
        var spec = new VariantSpec(320, 80, true); // lossless is larger than the JPEG
        var r = await s.Get<ImageVariantCache>().GetOrCreateAsync(Source, spec, TestContext.Current.CancellationToken);
        Assert.Equal(VariantOutcome.DroppedLarger, r.Outcome);
        var rel = VariantPathBuilder.Build("/pics/baseline.jpg", 320, r.Key!);
        s.Get<DevVariantRegistry>().Register(rel, Source, spec, r.Key!, "/pics/baseline.jpg");
        Assert.Equal(404, (int)(await s.Client.GetAsync("/" + rel, TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task StaleHashAfterSourceEditIs404()
    {
        using var s = await Start();
        var (url, _) = await Register(s, Source);
        File.Copy(FixturePath("progressive.jpg"), Source, true);
        Assert.Equal(404, (int)(await s.Client.GetAsync(url, TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task PathBaseInRequestPathOrAlreadyStrippedBothMatch()
    {
        using var viaPath = await Start(pathBase: "/repo");
        var (url, _) = await Register(viaPath, Source);
        Assert.Equal(200, (int)(await viaPath.Client.GetAsync("/repo" + url, TestContext.Current.CancellationToken)).StatusCode);
        using var stripped = await Start(pathBase: "/repo", usePathBase: true);
        var (url2, _) = await Register(stripped, Source);
        Assert.Equal(200, (int)(await stripped.Client.GetAsync("/repo" + url2, TestContext.Current.CancellationToken)).StatusCode);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task MiddlewareIsAbsentDuringExport(string environment)
    {
        using var s = await Start(environment, export: true);
        var (url, _) = await Register(s, Source);
        Assert.Equal(418, (int)(await s.Client.GetAsync(url, TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task IsDevelopmentOptionActivatesOutermostServingInProductionWithoutWarning()
    {
        using var s = await Start("Production", export: false, isDevelopment: true);
        var (url, _) = await Register(s, Source);
        var resp = await s.Client.GetAsync(url, TestContext.Current.CancellationToken);
        Assert.Equal(200, (int)resp.StatusCode);
        Assert.Equal("image/webp", resp.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(s.Log.Snapshot(), m => m.Contains("serving live-rendered image variant", StringComparison.Ordinal));
    }

    private sealed class ImageHomePage : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder b)
        {
            b.OpenComponent<BevelImage>(0);
            b.AddComponentParameter(1, nameof(BevelImage.Src), "/pics/baseline.jpg");
            b.AddComponentParameter(2, nameof(BevelImage.Alt), "sample");
            b.CloseComponent();
        }
    }

    private sealed class NotFoundPage : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder b)
        {
            b.OpenElement(0, "h1");
            b.AddContent(1, "custom-404-page");
            b.CloseElement();
        }
    }

    private sealed record TwoSegItem(string Section, string Slug);

    private sealed class TwoSegPage : ComponentBase
    {
        [Parameter] public TwoSegItem Model { get; set; } = default!;

        protected override void BuildRenderTree(RenderTreeBuilder b)
        {
            b.OpenElement(0, "p");
            b.AddContent(1, $"{Model.Section}/{Model.Slug}");
            b.CloseElement();
        }
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
            Task.FromResult(AuthenticateResult.NoResult());
    }

    private static string[] ExtractSrcsetUrls(string html) =>
        Regex.Match(html, "srcset=\"([^\"]+)\"").Groups[1].Value
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(static c => c.Split(' ', 2)[0])
            .ToArray();

    private async Task<(WebApplication App, HttpClient Client, ListLogger Log)> StartAppAsync(
        Action<BevelOptions>? configureBevel = null,
        Action<IServiceCollection>? configureServices = null,
        Action<WebApplication>? configureApp = null,
        string environment = "Production")
    {
        var log = new ListLogger();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = _root,
            EnvironmentName = environment,
            WebRootPath = "wwwroot",
        });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton<ILoggerProvider>(log);
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            configureBevel?.Invoke(o);
        });
        builder.Services.AddBevelImages();
        configureServices?.Invoke(builder.Services);
        var app = builder.Build();
        configureApp?.Invoke(app);
        await app.StartAsync(TestContext.Current.CancellationToken);
        return (app, app.GetTestClient(), log);
    }

    [Fact]
    public async Task ProductionLiveRenderWithoutExportServesVariantsAndWarnsOnce()
    {
        var (app, client, log) = await StartAppAsync(configureApp: a =>
        {
            a.UseStaticFiles();
            a.MapStatic<ImageHomePage>("/");
        });
        await using var _ = app;

        var html = await client.GetStringAsync("/", TestContext.Current.CancellationToken);
        var urls = ExtractSrcsetUrls(html);
        Assert.True(urls.Length >= 2, $"Expected multiple srcset variants in: {html}");

        foreach (var url in urls)
        {
            var resp = await client.GetAsync(url, TestContext.Current.CancellationToken);
            Assert.Equal(200, (int)resp.StatusCode);
            Assert.Equal("image/webp", resp.Content.Headers.ContentType?.MediaType);
            Assert.Equal("no-cache", resp.Headers.CacheControl?.ToString());
            Assert.NotEmpty(await resp.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        }

        Assert.Single(log.Snapshot(), m => m.Contains("serving live-rendered image variant", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ProductionStaticVariantFileInWwwrootTakesPrecedenceWithoutWarning()
    {
        var (app, client, log) = await StartAppAsync(configureApp: a =>
        {
            a.UseStaticFiles();
            a.MapStatic<ImageHomePage>("/");
        });
        await using var _ = app;

        var html = await client.GetStringAsync("/", TestContext.Current.CancellationToken);
        var firstUrl = ExtractSrcsetUrls(html)[0];
        var diskPath = Path.Combine(_web, firstUrl.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(diskPath)!);
        var marker = "exported-webp-marker"u8.ToArray();
        await File.WriteAllBytesAsync(diskPath, marker, TestContext.Current.CancellationToken);

        var resp = await client.GetAsync(firstUrl, TestContext.Current.CancellationToken);
        Assert.Equal(200, (int)resp.StatusCode);
        Assert.Equal(marker, await resp.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        Assert.DoesNotContain(log.Snapshot(), m => m.Contains("serving live-rendered image variant", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ProductionStatusCodePagesAndParameterRouteServeRegisteredVariantAnd404Unregistered()
    {
        var (app, client, _) = await StartAppAsync(configureApp: a =>
        {
            a.UseStatusCodePagesWithReExecute("/404.html");
            a.UseStaticFiles();
            a.MapStatic<ImageHomePage>("/");
            a.MapStatic<NotFoundPage>("/404.html");
            a.MapStatic<TwoSegPage>("/{Section}/{Slug}", () => new[] { new TwoSegItem("docs", "intro") });
        });
        await using var _ = app;

        var html = await client.GetStringAsync("/", TestContext.Current.CancellationToken);
        var firstUrl = ExtractSrcsetUrls(html)[0];
        var ok = await client.GetAsync(firstUrl, TestContext.Current.CancellationToken);
        Assert.Equal(200, (int)ok.StatusCode);
        Assert.Equal("image/webp", ok.Content.Headers.ContentType?.MediaType);

        var cache = app.Services.GetRequiredService<ImageVariantCache>();
        var encodesBefore = cache.EncodeCount;
        var missing = await client.GetAsync("/pics/baseline.480w.00000000.webp", TestContext.Current.CancellationToken);
        Assert.Equal(404, (int)missing.StatusCode);
        Assert.Contains("custom-404-page", await missing.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(encodesBefore, cache.EncodeCount);
    }

    [Fact]
    public async Task ProductionFallbackPolicyEnforcedBeforeLiveVariantServing()
    {
        var (app, client, _) = await StartAppAsync(
            configureServices: s =>
            {
                s.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });
                s.AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
            },
            configureApp: a =>
            {
                a.UseStaticFiles();
                a.UseAuthentication();
                a.UseAuthorization();
                a.MapStatic<ImageHomePage>("/").AllowAnonymous();
            });
        await using var _ = app;

        var html = await client.GetStringAsync("/", TestContext.Current.CancellationToken);
        var firstUrl = ExtractSrcsetUrls(html)[0];
        var resp = await client.GetAsync(firstUrl, TestContext.Current.CancellationToken);
        Assert.True((int)resp.StatusCode is 401 or 403, $"Expected 401 or 403, got {(int)resp.StatusCode}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProductionWithPathBaseAndParameterRouteServesLiveVariants(bool usePathBase)
    {
        var (app, client, _) = await StartAppAsync(
            configureBevel: o => o.PathBase = "/repo",
            configureApp: a =>
            {
                if (usePathBase) a.UsePathBase("/repo");
                a.UseStaticFiles();
                a.MapStatic<ImageHomePage>("/");
                a.MapStatic<TwoSegPage>("/{Section}/{Slug}", () => new[] { new TwoSegItem("docs", "intro") });
            });
        await using var _ = app;

        var pageUrl = usePathBase ? "/repo/" : "/";
        var html = await client.GetStringAsync(pageUrl, TestContext.Current.CancellationToken);
        var urls = ExtractSrcsetUrls(html);
        Assert.NotEmpty(urls);
        Assert.All(urls, u => Assert.StartsWith("/repo/pics/", u, StringComparison.Ordinal));

        foreach (var url in urls)
        {
            var resp = await client.GetAsync(url, TestContext.Current.CancellationToken);
            Assert.Equal(200, (int)resp.StatusCode);
            Assert.Equal("image/webp", resp.Content.Headers.ContentType?.MediaType);
        }
    }
}
