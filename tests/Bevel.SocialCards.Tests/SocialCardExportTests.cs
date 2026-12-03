using System.Text.RegularExpressions;
using Bevel.SocialCards.Internal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bevel.SocialCards.Tests;

/// <summary>Renderer that fails for chosen titles and otherwise returns title-dependent bytes.</summary>
public sealed class FlakyRenderer(string failTitle, byte marker) : ISocialCardRenderer
{
    public ValueTask<SocialCardResult> RenderAsync(SocialCardRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Card.Title == failTitle) throw new InvalidOperationException("boom");
        return ValueTask.FromResult(new SocialCardResult(new byte[] { 0x89, 0x50, 0x4E, 0x47, marker }));
    }

    public ValueTask<IReadOnlyList<string>?> GetCacheKeyAsync(SocialCardRequest request, CancellationToken cancellationToken = default) => new((IReadOnlyList<string>?)null);
}

/// <summary>Export behaviour end to end: real engine for asset warnings, fake renderers for atomicity and counts.</summary>
public sealed class SocialCardExportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-sc-exp-" + Guid.NewGuid().ToString("N"));
    private readonly LogSink _logs = new();
    private readonly Posts _posts = new();

    public SocialCardExportTests() => Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private string Out => Path.Combine(_root, "out");

    private WebApplication Build(Action<BevelSocialCardOptions>? options = null, Action<IServiceCollection>? services = null, Func<Post, SocialCardData?>? selector = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root, WebRootPath = Path.Combine(_root, "wwwroot") });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Debug);
        builder.Logging.AddProvider(_logs);
        builder.Services.AddSingleton(_posts);
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = Out;
        });
        builder.Services.AddBevelSocialCards(o =>
        {
            o.MaxParallelism = 2;
            options?.Invoke(o);
        });
        services?.Invoke(builder.Services);
        var app = builder.Build();
        app.MapSocialCards<Post>("/cards/{Slug}.png", (Posts p) => p.Items, selector ?? (p => p.Skip ? null : new SocialCardData { Title = p.Title }));
        return app;
    }

    [Fact]
    public async Task Missing_asset_during_a_real_export_warns_BEVEL102_and_the_export_succeeds()
    {
        var ct = TestContext.Current.CancellationToken;
        _posts.Items = [new("a", "Alpha")];
        await using var app = Build(selector: p => new SocialCardData { Title = p.Title, Background = "nope.png" });
        await app.ExportStaticSiteAsync(cancellationToken: ct);

        Assert.True(File.Exists(Path.Combine(Out, "cards", "a.png")));
        Assert.Contains(_logs.Lines, l => l.Contains("BEVEL102", StringComparison.Ordinal) && l.Contains("nope.png", StringComparison.Ordinal) && l.StartsWith("warning", StringComparison.Ordinal));
    }

    [Fact]
    public async Task External_url_in_site_css_warns_BEVEL102_because_the_engine_never_fetches_the_network()
    {
        // Decision: every URL the engine cannot serve from the asset source warns, external ones included (they are never fetched).
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Combine(_root, "wwwroot", "site.css"), "body{background-image:url('https://example.com/x.png')}", ct);
        _posts.Items = [new("a", "Alpha")];
        await using var app = Build(o => o.Stylesheets.Add("site.css"));
        await app.ExportStaticSiteAsync(cancellationToken: ct);

        Assert.True(File.Exists(Path.Combine(Out, "cards", "a.png")));
        Assert.Contains(_logs.Lines, l => l.Contains("BEVEL102", StringComparison.Ordinal) && l.Contains("https://example.com/x.png", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Mixed_run_counts_generated_skipped_and_ignores_the_null_selector_item()
    {
        var ct = TestContext.Current.CancellationToken;
        _posts.Items = [new("a", "Alpha"), new("b", "Beta"), new("c", "Gamma", Skip: true)];
        await using (var first = Build(services: s => s.AddSingleton<ISocialCardRenderer>(new CountingRenderer(r => [r.Card.Title]))))
        {
            await first.ExportStaticSiteAsync(cancellationToken: ct);
        }

        _posts.Items = [new("a", "Alpha"), new("b", "Beta"), new("d", "Delta"), new("c", "Gamma", Skip: true)];
        await using var second = Build(services: s => s.AddSingleton<ISocialCardRenderer>(new CountingRenderer(r => [r.Card.Title])));
        await second.ExportStaticSiteAsync(cancellationToken: ct);

        Assert.Single(_logs.Lines, l => Regex.IsMatch(l, @"^Social cards: 1 generated, 2 skipped \(\d+\.\ds\)$"));
        Assert.True(File.Exists(Path.Combine(Out, "cards", "d.png")));
        Assert.False(File.Exists(Path.Combine(Out, "cards", "c.png")));
    }

    [Fact]
    public async Task Failed_render_mid_export_leaves_previous_output_intact_and_no_partial_files()
    {
        var ct = TestContext.Current.CancellationToken;
        _posts.Items = [new("a", "Alpha"), new("b", "Beta")];
        await using (var ok = Build(services: s => s.AddSingleton<ISocialCardRenderer>(new FlakyRenderer("none", 1))))
        {
            await ok.ExportStaticSiteAsync(cancellationToken: ct);
        }

        var before = await File.ReadAllBytesAsync(Path.Combine(Out, "cards", "a.png"), ct);
        var beforeFiles = Directory.GetFiles(Out, "*", SearchOption.AllDirectories).Order().ToArray();

        await using var bad = Build(services: s => s.AddSingleton<ISocialCardRenderer>(new FlakyRenderer("Beta", 2)));
        await Assert.ThrowsAnyAsync<Exception>(() => bad.ExportStaticSiteAsync(cancellationToken: ct));

        Assert.Equal(before, await File.ReadAllBytesAsync(Path.Combine(Out, "cards", "a.png"), ct));
        Assert.Equal(beforeFiles, Directory.GetFiles(Out, "*", SearchOption.AllDirectories).Order().ToArray());
        Assert.All(Directory.GetFiles(Out, "*.png", SearchOption.AllDirectories), f => Assert.Equal(5, new FileInfo(f).Length));
    }

    [Fact]
    public async Task Engine_never_exceeds_MaxParallelism()
    {
        var ct = TestContext.Current.CancellationToken;
        var source = new ConcurrencyProbeSource();
        var engine = new SocialCardHtmlEngine(2);
        Assert.Equal(2, engine.MaxParallelism);
        var vp = new SocialCardViewport(200, 100);
        await Task.WhenAll(Enumerable.Range(0, 6).Select(i => engine
            .RenderAsync("<html><body><img src='/_card/assets/p" + i + ".png'></body></html>", source, vp, ct).AsTask()));

        Assert.True(source.Calls >= 6, "probe must have been reached by every render");
        Assert.InRange(source.Max, 1, 2);
    }

    private sealed class ConcurrencyProbeSource : ISocialCardAssetSource
    {
        private int _now;
        public int Max;
        public int Calls;

        public async ValueTask<SocialCardAsset?> TryGetAsync(string path, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            var n = Interlocked.Increment(ref _now);
            int m;
            while (n > (m = Volatile.Read(ref Max)) && Interlocked.CompareExchange(ref Max, n, m) != m) { }
            await Task.Delay(50, CancellationToken.None);
            Interlocked.Decrement(ref _now);
            return null;
        }
    }
}
