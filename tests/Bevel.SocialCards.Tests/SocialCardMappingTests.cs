using System.Collections.Concurrent;
using System.Net;
using Bevel.SocialCards.Internal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bevel.SocialCards.Tests;

public sealed record Post(string Slug, string Title, string? Template = null, bool Skip = false);

public sealed class Posts
{
    public List<Post> Items { get; set; } = [new("a", "Alpha"), new("b", "Beta"), new("c", "Gamma", Skip: true)];
}

public sealed class LogSink : ILoggerProvider
{
    public ConcurrentQueue<string> Lines { get; } = new();

    public int Generated => Lines.Count(l => l.Contains("generated (", StringComparison.Ordinal));
    public int Skipped => Lines.Count(l => l.Contains("skipped (cache)", StringComparison.Ordinal));

    public ILogger CreateLogger(string categoryName) => new L(this, categoryName);
    public void Dispose() { }

    private sealed class L(LogSink s, string cat) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (cat.Contains("SocialCard", StringComparison.Ordinal)) s.Lines.Enqueue(formatter(state, exception));
        }
    }
}

/// <summary>A renderer that is not the HTML one: counts calls, optionally supplies a cache key.</summary>
public sealed class CountingRenderer(Func<SocialCardRequest, IReadOnlyList<string>?> key) : ISocialCardRenderer
{
    public static readonly byte[] Fake = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];
    public int Renders;

    public ValueTask<SocialCardResult> RenderAsync(SocialCardRequest request, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref Renders);
        return ValueTask.FromResult(new SocialCardResult(Fake));
    }

    public ValueTask<IReadOnlyList<string>?> GetCacheKeyAsync(SocialCardRequest request, CancellationToken cancellationToken = default) => new(key(request));
}

public sealed class SocialCardMappingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-sc-map-" + Guid.NewGuid().ToString("N"));
    private readonly LogSink _logs = new();
    private readonly Posts _posts = new();

    public SocialCardMappingTests() => Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private string Out => Path.Combine(_root, "out");

    private WebApplication Build(
        Action<BevelSocialCardOptions>? options = null,
        Action<WebApplication>? map = null,
        Action<IServiceCollection>? services = null)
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
        (map ?? (a => a.MapSocialCards<Post>("/cards/{Slug}.png", (Posts p) => p.Items, p => p.Skip ? null : new SocialCardData { Title = p.Title, Template = p.Template })))(app);
        return app;
    }

    private static bool IsPng(byte[] b) => b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47;

    [Fact]
    public async Task Live_get_returns_png_and_skipped_item_is_404()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build();
        await app.StartAsync(ct);
        using var client = app.GetTestClient();

        using var ok = await client.GetAsync("/cards/a.png", ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("image/png", ok.Content.Headers.ContentType?.MediaType);
        Assert.True(IsPng(await ok.Content.ReadAsByteArrayAsync(ct)));

        using var skipped = await client.GetAsync("/cards/c.png", ct);
        Assert.Equal(HttpStatusCode.NotFound, skipped.StatusCode);
        Assert.Equal(1, _logs.Generated);
    }

    [Fact]
    public async Task Export_writes_pngs_and_manifest_skips_null_selector_and_makes_no_html_alias()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build();
        var result = await app.ExportStaticSiteAsync(cancellationToken: ct);

        Assert.True(IsPng(await File.ReadAllBytesAsync(Path.Combine(Out, "cards", "a.png"), ct)));
        Assert.True(IsPng(await File.ReadAllBytesAsync(Path.Combine(Out, "cards", "b.png"), ct)));
        Assert.False(File.Exists(Path.Combine(Out, "cards", "c.png")));
        Assert.Equal(2, result.Files.Count(f => f.ContentType == "image/png"));
        Assert.DoesNotContain(result.Files, f => f.Route.Contains("/c."));
        var manifest = await File.ReadAllTextAsync(Path.Combine(Out, ".bevel-output.json"), ct);
        Assert.Contains("cards/a.png", manifest);
        Assert.DoesNotContain("cards/c.png", manifest);
        Assert.Empty(Directory.GetFiles(Out, "*.html", SearchOption.AllDirectories));

        var urls = app.Services.GetRequiredService<SocialCardUrls>();
        Assert.Equal("/cards/a.png", urls.ForItem(_posts.Items[0]));
        Assert.Null(urls.ForItem(_posts.Items[2]));
        Assert.True(urls.IsSkipped(_posts.Items[2]));
    }

    [Fact]
    public async Task Second_export_is_all_cache_hits_even_in_a_new_process_and_prunes_nothing_needed()
    {
        var ct = TestContext.Current.CancellationToken;
        await using (var first = Build())
        {
            await first.ExportStaticSiteAsync(cancellationToken: ct);
        }

        Assert.Equal(2, _logs.Generated);
        Assert.True(File.Exists(Path.Combine(_root, "obj", "bevel", "social-card-cache", "index.json")));

        await using var second = Build();
        await second.ExportStaticSiteAsync(cancellationToken: ct);
        Assert.Equal(2, _logs.Generated); // no new engine renders
        Assert.Equal(2, _logs.Skipped);
        var export = (await second.GetBevelStatsAsync(ct)).Export!;
        Assert.Equal(0, export.Written);
    }

    [Fact]
    public async Task Changing_one_items_template_regenerates_only_that_image()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build(o => { o.AddTemplate<LaunchCard>("launch"); });
        await app.ExportStaticSiteAsync(cancellationToken: ct);
        Assert.Equal(2, _logs.Generated);
        var before = await File.ReadAllBytesAsync(Path.Combine(Out, "cards", "b.png"), ct);

        _posts.Items = [new("a", "Alpha"), new("b", "Beta", Template: "Launch"), new("c", "Gamma", Skip: true)];
        await app.ExportStaticSiteAsync(cancellationToken: ct);
        Assert.Equal(3, _logs.Generated);
        Assert.Equal(1, _logs.Skipped);
        Assert.NotEqual(before, await File.ReadAllBytesAsync(Path.Combine(Out, "cards", "b.png"), ct));
    }

    [Fact]
    public async Task Same_item_under_two_mappings_with_different_templates_gets_two_cache_entries()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build(map: a =>
        {
            a.MapSocialCards<Post>("/one/{Slug}.png", (Posts p) => p.Items.Take(1).ToList(), p => new SocialCardData { Title = p.Title }).UseTemplate<HeroCard>();
            a.MapSocialCards<Post>("/two/{Slug}.png", (Posts p) => p.Items.Take(1).ToList(), p => new SocialCardData { Title = p.Title }).UseTemplate<LaunchCard>();
        });
        await app.ExportStaticSiteAsync(cancellationToken: ct);
        Assert.Equal(2, _logs.Generated);
        var one = await File.ReadAllBytesAsync(Path.Combine(Out, "one", "a.png"), ct);
        var two = await File.ReadAllBytesAsync(Path.Combine(Out, "two", "a.png"), ct);
        Assert.NotEqual(one, two);

        var index = await File.ReadAllTextAsync(Path.Combine(_root, "obj", "bevel", "social-card-cache", "index.json"), ct);
        Assert.Equal(2, System.Text.Json.JsonDocument.Parse(index).RootElement.EnumerateObject().Count());
    }

    [Fact]
    public async Task Derived_data_flows_to_typed_template_and_wrong_data_is_BEVEL103()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var good = Build(map: a => a.MapSocialCards<Post>("/cards/{Slug}.png", (Posts p) => p.Items.Take(1).ToList(),
            p => new MyCardData { Title = p.Title, Badge = "b" }).UseTemplate<MyCard2>());
        await good.ExportStaticSiteAsync(cancellationToken: ct);
        Assert.True(IsPng(await File.ReadAllBytesAsync(Path.Combine(Out, "cards", "a.png"), ct)));

        await using var bad = Build(map: a => a.MapSocialCards<Post>("/cards/{Slug}.png", (Posts p) => p.Items.Take(1).ToList(),
            p => new SocialCardData { Title = p.Title }).UseTemplate<MyCard2>());
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => bad.ExportStaticSiteAsync(cancellationToken: ct));
        Assert.Contains("BEVEL103", ex.ToString());
    }

    [Fact]
    public async Task Unknown_template_name_fails_the_export_with_BEVEL107()
    {
        var ct = TestContext.Current.CancellationToken;
        _posts.Items = [new("a", "Alpha", Template: "nope")];
        await using var app = Build(o => o.AddTemplate<LaunchCard>("launch"));
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => app.ExportStaticSiteAsync(cancellationToken: ct));
        Assert.Contains("BEVEL107", ex.ToString());
        Assert.Contains("'launch'", ex.ToString());
    }

    [Fact]
    public async Task Blank_title_fails_with_BEVEL103()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build(map: a => a.MapSocialCards<Post>("/cards/{Slug}.png", (Posts p) => p.Items, p => new SocialCardData { Title = "" }));
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => app.ExportStaticSiteAsync(cancellationToken: ct));
        Assert.Contains("BEVEL103", ex.ToString());
    }

    [Fact]
    public async Task Single_route_card_exports_and_null_selector_is_BEVEL103()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build(map: a => a.MapSocialCard("/cards/home.png", _ => new SocialCardData { Title = "Home" }).UseTemplate<HeroCard>());
        await app.ExportStaticSiteAsync(cancellationToken: ct);
        Assert.True(IsPng(await File.ReadAllBytesAsync(Path.Combine(Out, "cards", "home.png"), ct)));
        Assert.True(app.Services.GetRequiredService<SocialCardUrls>().IsGeneratedRoute("/cards/home.png"));

        await using var nul = Build(map: a => a.MapSocialCard("/cards/home.png", _ => null));
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => nul.ExportStaticSiteAsync(cancellationToken: ct));
        Assert.Contains("BEVEL103", ex.ToString());
    }

    [Fact]
    public void Mapping_builder_is_frozen_after_first_use()
    {
        var config = new SocialCardMappingConfig();
        config.Freeze();
        Assert.Throws<InvalidOperationException>(() => config.Style = "x");
        Assert.Throws<InvalidOperationException>(() => config.AddStylesheet("x.css"));
    }

    [Fact]
    public async Task Custom_renderer_with_cache_key_skips_render_on_hit()
    {
        var ct = TestContext.Current.CancellationToken;
        var r1 = new CountingRenderer(req => [req.Card.Title]);
        await using (var first = Build(services: s => s.AddSingleton<ISocialCardRenderer>(r1)))
        {
            await first.ExportStaticSiteAsync(cancellationToken: ct);
        }

        Assert.Equal(2, r1.Renders);
        Assert.Equal(CountingRenderer.Fake, await File.ReadAllBytesAsync(Path.Combine(Out, "cards", "a.png"), ct));

        var r2 = new CountingRenderer(req => [req.Card.Title]);
        await using (var second = Build(services: s => s.AddSingleton<ISocialCardRenderer>(r2)))
        {
            await second.ExportStaticSiteAsync(cancellationToken: ct);
        }

        Assert.Equal(0, r2.Renders);
        Assert.Equal(2, _logs.Skipped);

        // a changed key part renders only that item
        _posts.Items = [new("a", "Alpha"), new("b", "Beta CHANGED"), new("c", "Gamma", Skip: true)];
        var r3 = new CountingRenderer(req => [req.Card.Title]);
        await using var third = Build(services: s => s.AddSingleton<ISocialCardRenderer>(r3));
        await third.ExportStaticSiteAsync(cancellationToken: ct);
        Assert.Equal(1, r3.Renders);
    }

    [Fact]
    public async Task Custom_renderer_returning_null_key_always_renders()
    {
        var ct = TestContext.Current.CancellationToken;
        var r = new CountingRenderer(_ => null);
        await using var app = Build(services: s => s.AddSingleton<ISocialCardRenderer>(r));
        await app.ExportStaticSiteAsync(cancellationToken: ct);
        await app.ExportStaticSiteAsync(cancellationToken: ct);
        Assert.Equal(4, r.Renders);
        Assert.Equal(0, _logs.Skipped);
    }
}
