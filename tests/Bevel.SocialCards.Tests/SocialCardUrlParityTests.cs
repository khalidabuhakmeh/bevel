using System.Net;
using Bevel.SocialCards.Internal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bevel.SocialCards.Tests;

public sealed record ParityMeta(string Slug);

public sealed record ParityDoc(string Slug, ParityMeta Meta, DateTime Date, string Path, string Title = "T");

public sealed class ParityDocs
{
    public List<ParityDoc> Items { get; set; } = [];
}

/// <summary>The og:image URL from <see cref="SocialCardUrls.ForItem"/> must be the route the exporter writes and the live route that serves 200.</summary>
public sealed class SocialCardUrlParityTests : IDisposable
{
    private readonly string _root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bevel-sc-par-" + Guid.NewGuid().ToString("N"));

    public SocialCardUrlParityTests() => Directory.CreateDirectory(System.IO.Path.Combine(_root, "wwwroot"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(string pattern, ParityDocs docs, out Action<Action<SocialCardMappingBuilder>> mapped)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root, WebRootPath = System.IO.Path.Combine(_root, "wwwroot") });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(docs);
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = System.IO.Path.Combine(_root, "out");
        });
        builder.Services.AddBevelSocialCards(o => o.MaxParallelism = 2);
        builder.Services.AddSingleton<ISocialCardRenderer>(new CountingRenderer(r => [r.Card.Title]));
        var app = builder.Build();
        var b = app.MapSocialCards<ParityDoc>(pattern, (ParityDocs d) => d.Items, d => new SocialCardData { Title = d.Title });
        mapped = configure => configure(b);
        return app;
    }

    public static TheoryData<string, ParityDoc> Cases => new()
    {
        { "/cards/{Slug}.png", new("hello", new("m"), new(2025, 3, 9), "x") },
        { "/cards/{Meta.Slug}.png", new("hello", new("nested-slug"), new(2025, 3, 9), "x") },
        { "/cards/{Date:yyyy-MM}/{Slug}.png", new("hello", new("m"), new(2025, 3, 9), "x") },
        { "/cards/{Slug}.png", new("a b é#+&", new("m"), new(2025, 3, 9), "x") },
        { "/cards/{Slug}.png", new("日本語", new("m"), new(2025, 3, 9), "x") },
        { "/files/{*Path}", new("s", new("m"), new(2025, 3, 9), "docs/guide/intro") },
        { "/files/{**Path}", new("s", new("m"), new(2025, 3, 9), "docs/a b/é#x+y") },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task ForItem_equals_the_exported_route_and_the_live_route_serves_200(string pattern, ParityDoc item)
    {
        var ct = TestContext.Current.CancellationToken;
        var docs = new ParityDocs { Items = [item] };

        await using (var app = Build(pattern, docs, out _))
        {
            var url = app.Services.GetRequiredService<SocialCardUrls>().ForItem(item);
            Assert.NotNull(url);
            var result = await app.ExportStaticSiteAsync(cancellationToken: ct);
            var png = Assert.Single(result.Files, f => f.ContentType == "image/png");
            Assert.Equal(url, png.Route.StartsWith('/') ? png.Route : "/" + png.Route);
        }

        await using (var app = Build(pattern, docs, out _))
        {
            await app.StartAsync(ct);
            var url = app.Services.GetRequiredService<SocialCardUrls>().ForItem(item)!;
            using var client = app.GetTestClient();
            using var response = await client.GetAsync(url, ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task WithName_after_first_use_throws_InvalidOperationException()
    {
        var ct = TestContext.Current.CancellationToken;
        var docs = new ParityDocs { Items = [new("a", new("m"), new(2025, 1, 1), "x")] };
        await using var app = Build("/cards/{Slug}.png", docs, out var configure);
        configure(b => b.WithName("ok"));
        await app.StartAsync(ct);
        using var client = app.GetTestClient();
        using var response = await client.GetAsync("/cards/a.png", ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        configure(b => Assert.Throws<InvalidOperationException>(() => b.WithName("late")));
    }

    [Fact]
    public async Task Second_export_in_one_process_prunes_cards_removed_since_the_first()
    {
        var ct = TestContext.Current.CancellationToken;
        var docs = new ParityDocs
        {
            Items = [new("a", new("m"), new(2025, 1, 1), "x", "A"), new("b", new("m"), new(2025, 1, 1), "x", "B"), new("c", new("m"), new(2025, 1, 1), "x", "C")],
        };
        await using var app = Build("/cards/{Slug}.png", docs, out _);
        var blobs = System.IO.Path.Combine(_root, SocialCardCache.DefaultRelativePath, "blobs");
        var index = System.IO.Path.Combine(_root, SocialCardCache.DefaultRelativePath, "index.json");

        await app.ExportStaticSiteAsync(cancellationToken: ct);
        Assert.Equal(3, Directory.GetFiles(blobs, "*.png").Length);

        docs.Items.RemoveAt(2);
        await app.ExportStaticSiteAsync(cancellationToken: ct);

        Assert.Equal(2, Directory.GetFiles(blobs, "*.png").Length);
        var json = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(index, ct));
        Assert.Equal(2, json.RootElement.EnumerateObject().Count());
        Assert.True(File.Exists(System.IO.Path.Combine(_root, "out", "cards", "a.png")));
    }
}
