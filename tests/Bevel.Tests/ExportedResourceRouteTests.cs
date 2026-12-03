using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bevel.Tests;

/// <summary>Binary item routes (<c>MapStaticItems</c>): live serving, byte-exact export, manifest, dedup, exclusion.</summary>
public sealed class ExportedResourceRouteTests : IDisposable
{
    private static readonly byte[] Payload = [0x89, 0x00, 0xFF];

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-res-{Guid.NewGuid():N}");

    public ExportedResourceRouteTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private sealed record Card(string Slug, bool Hidden = false);

    private sealed class Cards
    {
        public IReadOnlyList<Card> Items { get; } = [new("a"), new("b"), new("hidden", true)];
    }

    private WebApplication Build(BevelOutputStyle style = BevelOutputStyle.DirectoryIndex)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Path.Combine(_root, "wwwroot") });
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<Cards>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = Path.Combine(_root, "out");
            o.OutputStyle = style;
        });
        var app = builder.Build();
        app.MapStaticItems<Card>("/x/{Slug}.png", (Cards c) => c.Items,
            (card, _, _) => Task.FromResult(Results.Bytes(Payload, "image/png")),
            card => !card.Hidden);
        return app;
    }

    [Theory]
    [InlineData(BevelOutputStyle.DirectoryIndex)]
    [InlineData(BevelOutputStyle.FlatHtml)]
    public async Task Export_WritesByteIdenticalFiles_InManifest_NoHtmlAlias_AndDedupsOnReExport(BevelOutputStyle style)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build(style);
        var first = await app.ExportStaticSiteAsync(cancellationToken: ct);

        var path = Path.Combine(_root, "out", "x", "a.png");
        Assert.Equal(Payload, await File.ReadAllBytesAsync(path, ct));
        Assert.Equal(Payload, await File.ReadAllBytesAsync(Path.Combine(_root, "out", "x", "b.png"), ct));
        Assert.Contains(first.Files, f => f.RelativePath.Replace('\\', '/') == "x/a.png" && f.ContentType == "image/png");
        Assert.Equal(Payload.Length, first.Files.First(f => f.Route == "/x/a.png").ByteCount);

        var manifest = await File.ReadAllTextAsync(Path.Combine(_root, "out", ".bevel-output.json"), ct);
        Assert.Contains("x/a.png", manifest);
        Assert.Contains("x/b.png", manifest);

        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "out"), "*.png.html", SearchOption.AllDirectories));
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "out", "x"), "*.html", SearchOption.AllDirectories));

        // Excluded item: no route, no file.
        Assert.DoesNotContain(first.Files, f => f.Route.Contains("hidden"));
        Assert.False(File.Exists(Path.Combine(_root, "out", "x", "hidden.png")));

        var written = File.GetLastWriteTimeUtc(path);
        await Task.Delay(50, ct);
        await app.ExportStaticSiteAsync(cancellationToken: ct);
        var export = (await app.GetBevelStatsAsync(ct)).Export!;
        Assert.Equal(0, export.Written);
        Assert.True(export.Unchanged >= 2);
        Assert.Equal(written, File.GetLastWriteTimeUtc(path));
        Assert.Equal(Payload, await File.ReadAllBytesAsync(path, ct));
    }

    [Fact]
    public async Task Live_ServesBytesWithContentType_AndExcludedItemIs404()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build(BevelOutputStyle.FlatHtml);
        await app.StartAsync(ct);
        using var client = app.GetTestClient();

        using var ok = await client.GetAsync("/x/a.png", ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("image/png", ok.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Payload, await ok.Content.ReadAsByteArrayAsync(ct));

        using var hidden = await client.GetAsync("/x/hidden.png", ct);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);

        using var alias = await client.GetAsync("/x/a.png.html", ct);
        Assert.Equal(HttpStatusCode.NotFound, alias.StatusCode);
    }

    [Fact]
    public async Task Routes_AreListedAsNonPages_WithInferredContentType_AndExcludedItemsAbsent()
    {
        await using var app = Build();
        var registry = app.Services.GetRequiredService<BevelEndpointRegistry>();
        var routes = await registry.GetRoutesAsync(app.Services, TestContext.Current.CancellationToken);
        Assert.Equal(["/x/a.png", "/x/b.png"], routes.Select(r => r.Path).Order().ToArray());
        Assert.All(routes, r =>
        {
            Assert.False(r.IsPage);
            Assert.Equal("image/png", r.ContentType);
        });
    }

    [Fact]
    public void BadTokenOrNoToken_ThrowsAtMapTime()
    {
        using var app = Build();
        Assert.Throws<InvalidOperationException>(() =>
            app.MapStaticItems<Card>("/y.png", (Cards c) => c.Items, (_, _, _) => Task.FromResult(Results.Empty)));
        Assert.Throws<InvalidOperationException>(() =>
            app.MapStaticItems<Card>("/y/{Nope}.png", (Cards c) => c.Items, (_, _, _) => Task.FromResult(Results.Empty)));
    }
}
