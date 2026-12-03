using System.IO.Compression;
using System.Net;
using System.Text.RegularExpressions;
using Bevel.SocialCards.Internal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bevel.SocialCards.Tests;

/// <summary>Renderer that is slow, so concurrent requests overlap.</summary>
public sealed class SlowRenderer : ISocialCardRenderer
{
    public int Renders;

    public async ValueTask<SocialCardResult> RenderAsync(SocialCardRequest request, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref Renders);
        await Task.Delay(300, cancellationToken);
        return new SocialCardResult(CountingRenderer.Fake);
    }

    public ValueTask<IReadOnlyList<string>?> GetCacheKeyAsync(SocialCardRequest request, CancellationToken cancellationToken = default) =>
        new([request.Card.Title]);
}

public sealed class SocialCardDevServingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-sc-dev-" + Guid.NewGuid().ToString("N"));
    private readonly LogSink _logs = new();
    private readonly Posts _posts = new();

    public SocialCardDevServingTests() => Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(Action<IServiceCollection>? services = null, Func<Post, SocialCardData?>? selector = null)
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
            o.OutputPath = Path.Combine(_root, "out");
        });
        builder.Services.AddBevelSocialCards(o => o.MaxParallelism = 2);
        services?.Invoke(builder.Services);
        var app = builder.Build();
        app.MapSocialCards<Post>("/cards/{Slug}.png", (Posts p) => p.Items, selector ?? (p => new SocialCardData { Title = p.Title, Background = "bg.png" }));
        return app;
    }

    private static byte[] Png(byte r, byte g, byte b)
    {
        static void Chunk(Stream s, string type, byte[] data)
        {
            var t = System.Text.Encoding.ASCII.GetBytes(type);
            var len = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(len, data.Length);
            s.Write(len);
            s.Write(t);
            s.Write(data);
            var crc = new System.IO.Hashing.Crc32();
            crc.Append(t);
            crc.Append(data);
            s.Write(crc.GetCurrentHash().AsSpan().ToArray().Reverse().ToArray());
        }

        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(ms, "IHDR", [0, 0, 0, 1, 0, 0, 0, 1, 8, 2, 0, 0, 0]);
        using (var z = new MemoryStream())
        {
            using (var zl = new ZLibStream(z, CompressionLevel.NoCompression, true)) zl.Write(new byte[] { 0, r, g, b });
            Chunk(ms, "IDAT", z.ToArray());
        }

        Chunk(ms, "IEND", []);
        return ms.ToArray();
    }

    [Fact]
    public async Task Etag_and_304_with_dev_cache_headers()
    {
        var ct = TestContext.Current.CancellationToken;
        var r = new CountingRenderer(req => [req.Card.Title]);
        await using var app = Build(s => s.AddSingleton<ISocialCardRenderer>(r));
        await app.StartAsync(ct);
        using var client = app.GetTestClient();

        using var first = await client.GetAsync("/cards/a.png", ct);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("image/png", first.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-cache", first.Headers.CacheControl?.ToString());
        var etag = first.Headers.ETag!.Tag;
        Assert.Equal(CountingRenderer.Fake, await first.Content.ReadAsByteArrayAsync(ct));

        using var req = new HttpRequestMessage(HttpMethod.Get, "/cards/a.png");
        req.Headers.TryAddWithoutValidation("If-None-Match", etag);
        using var second = await client.SendAsync(req, ct);
        Assert.Equal(HttpStatusCode.NotModified, second.StatusCode);
        Assert.Empty(await second.Content.ReadAsByteArrayAsync(ct));

        using var other = new HttpRequestMessage(HttpMethod.Get, "/cards/a.png");
        other.Headers.TryAddWithoutValidation("If-None-Match", "\"nope\"");
        using var third = await client.SendAsync(other, ct);
        Assert.Equal(HttpStatusCode.OK, third.StatusCode);
        Assert.Equal(1, r.Renders);
    }

    [Fact]
    public async Task Memory_lru_serves_repeat_requests_and_background_change_regenerates_without_restart()
    {
        var ct = TestContext.Current.CancellationToken;
        var bg = Path.Combine(_root, "wwwroot", "bg.png");
        await File.WriteAllBytesAsync(bg, Png(255, 0, 0), ct);
        _posts.Items = [new("a", "Alpha")];
        await using var app = Build();
        await app.StartAsync(ct);
        using var client = app.GetTestClient();

        using var r1 = await client.GetAsync("/cards/a.png", ct);
        using var r2 = await client.GetAsync("/cards/a.png", ct);
        Assert.Equal(r1.Headers.ETag, r2.Headers.ETag);
        Assert.Equal(1, _logs.Generated);
        Assert.Equal(1, _logs.Skipped);
        Assert.True(app.Services.GetRequiredService<SocialCardCache>().MemoryCount >= 1);

        await File.WriteAllBytesAsync(bg, Png(0, 0, 255), ct);
        File.SetLastWriteTimeUtc(bg, DateTime.UtcNow.AddMinutes(5));
        using var r3 = await client.GetAsync("/cards/a.png", ct);
        Assert.Equal(HttpStatusCode.OK, r3.StatusCode);
        Assert.NotEqual(r1.Headers.ETag, r3.Headers.ETag);
        Assert.Equal(2, _logs.Generated);
    }

    [Fact]
    public async Task Concurrent_requests_for_one_card_render_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var r = new SlowRenderer();
        await using var app = Build(s => s.AddSingleton<ISocialCardRenderer>(r));
        await app.StartAsync(ct);
        using var client = app.GetTestClient();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => client.GetAsync("/cards/a.png", ct)));
        Assert.All(responses, x => Assert.Equal(HttpStatusCode.OK, x.StatusCode));
        Assert.Equal(1, r.Renders);
        Assert.Equal(1, _logs.Generated);
        Assert.Equal(7, _logs.Skipped);
    }

    [Fact]
    public async Task Live_render_error_surfaces_the_BEVEL_code_and_is_logged()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build(selector: _ => new SocialCardData { Title = "" });
        await app.StartAsync(ct);
        using var client = app.GetTestClient();
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => client.GetAsync("/cards/a.png", ct));
        Assert.Contains("BEVEL103", ex.ToString());
        Assert.Contains("/reference/diagnostics/bevel103/", ex.ToString());
    }

    [Fact]
    public async Task Export_logs_summary_with_exact_format_and_counts()
    {
        var ct = TestContext.Current.CancellationToken;
        _posts.Items = [new("a", "Alpha"), new("b", "Beta")];
        await using (var first = Build(s => s.AddSingleton<ISocialCardRenderer>(new CountingRenderer(req => [req.Card.Title]))))
        {
            await first.ExportStaticSiteAsync(cancellationToken: ct);
        }

        Assert.Single(_logs.Lines, l => Regex.IsMatch(l, @"^Social cards: 2 generated, 0 skipped \(\d+\.\ds\)$"));

        await using (var second = Build(s => s.AddSingleton<ISocialCardRenderer>(new CountingRenderer(req => [req.Card.Title]))))
        {
            await second.ExportStaticSiteAsync(cancellationToken: ct);
        }

        Assert.Single(_logs.Lines, l => Regex.IsMatch(l, @"^Social cards: 0 generated, 2 skipped \(\d+\.\ds\)$"));
        Assert.Equal(4, _logs.Lines.Count(l => l.StartsWith("Social card /cards/", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Export_failure_carries_the_BEVEL_code_and_logs_no_summary()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build(selector: _ => new SocialCardData { Title = " " });
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => app.ExportStaticSiteAsync(cancellationToken: ct));
        Assert.Contains("BEVEL103", ex.ToString());
        Assert.DoesNotContain(_logs.Lines, l => l.StartsWith("Social cards:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("BEVEL101", 101)]
    [InlineData("BEVEL102", 102)]
    [InlineData("BEVEL103", 103)]
    [InlineData("BEVEL104", 104)]
    [InlineData("BEVEL105", 105)]
    [InlineData("BEVEL106", 106)]
    [InlineData("BEVEL107", 107)]
    public void Codes_link_to_their_catalogue_page_and_have_event_ids(string code, int id)
    {
        Assert.Equal($"https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/{code.ToLowerInvariant()}/", Diagnostics.HelpUrl(code));
        Assert.EndsWith(Diagnostics.HelpUrl(code), Diagnostics.Format(code, "x"));
        Assert.Equal(id, Diagnostics.EventFor(code).Id);
    }

    [Fact]
    public void Warning_messages_carry_code_and_help()
    {
        var glyphs = Diagnostics.MissingGlyphsMessage("/cards/a.png", [0x65E5]);
        Assert.StartsWith("warning BEVEL104: ", glyphs);
        Assert.Contains("U+65E5", glyphs);
        Assert.EndsWith("/bevel104/", glyphs);
        Assert.EndsWith("/bevel102/", Diagnostics.AssetNotFoundMessage("/cards/a.png", "/_card/assets/x.png"));
        Assert.EndsWith("/bevel106/", Diagnostics.CacheMessage("x"));
    }
}
