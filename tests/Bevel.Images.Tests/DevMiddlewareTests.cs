using Bevel.Images.Internal;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Builder;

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

    private async Task<Started> Start(string environment = "Development", bool export = false, string pathBase = "", bool usePathBase = false, bool prefixLinks = false)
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
                s.Configure<BevelOptions>(o => { o.PathBase = pathBase; o.ExportOnStart = export; });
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
    [InlineData("Production", false)]
    [InlineData("Development", true)] // export mode
    public async Task MiddlewareIsAbsentInProductionAndDuringExport(string environment, bool export)
    {
        using var s = await Start(environment, export);
        var (url, _) = await Register(s, Source);
        Assert.Equal(418, (int)(await s.Client.GetAsync(url, TestContext.Current.CancellationToken)).StatusCode);
    }
}
