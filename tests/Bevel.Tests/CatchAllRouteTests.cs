using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bevel.Tests;

/// <summary>Catch-all route tokens (<c>{*Path}</c>) bind to item properties; a suffix on a catch-all is rejected up front.</summary>
public sealed class CatchAllRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-catchall-{Guid.NewGuid():N}");

    public CatchAllRouteTests() => Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private sealed record Card(string Path);

    private sealed class Cards
    {
        public IReadOnlyList<Card> Items { get; } = [new("a.png"), new("deep/er/b.png")];
    }

    private WebApplication Build()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Path.Combine(_root, "wwwroot") });
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<Cards>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = Path.Combine(_root, "out");
        });
        var app = builder.Build();
        app.MapStaticItems<Card>("/cards/{*Path}", (Cards c) => c.Items,
            (card, _, _) => Task.FromResult(Results.Text(card.Path)));
        return app;
    }

    [Fact]
    public void Template_strips_the_catch_all_marker_for_binding_and_keeps_it_for_routing()
    {
        var t = new BevelRouteTemplate("/cards/{*Path}");
        Assert.Equal(["Path"], t.TokenPaths);
        Assert.Equal("/cards/{*Path}", t.LiveRoutePattern);
        Assert.Equal("/cards/deep/er/b.png", t.Bind(new Card("deep/er/b.png")));
        Assert.Equal("/cards/{**Path}", new BevelRouteTemplate("/cards/{**Path}").LiveRoutePattern);
    }

    [Fact]
    public async Task Live_requests_and_routes_resolve_nested_catch_all_values()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build();
        await app.StartAsync(ct);
        using var client = app.GetTestClient();
        Assert.Equal("deep/er/b.png", await client.GetStringAsync("/cards/deep/er/b.png", ct));
        using var missing = await client.GetAsync("/cards/nope.png", ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        var routes = await app.Services.GetRequiredService<BevelEndpointRegistry>().GetRoutesAsync(app.Services, ct);
        Assert.Equal(["/cards/a.png", "/cards/deep/er/b.png"], routes.Select(r => r.Path).Order().ToArray());
    }

    [Fact]
    public async Task Export_writes_nested_catch_all_files()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build();
        await app.ExportStaticSiteAsync(cancellationToken: ct);
        Assert.Equal("a.png", await File.ReadAllTextAsync(Path.Combine(_root, "out", "cards", "a.png"), ct));
        Assert.Equal("deep/er/b.png", await File.ReadAllTextAsync(Path.Combine(_root, "out", "cards", "deep", "er", "b.png"), ct));
    }

    [Theory]
    [InlineData("/cards/{*Path}.png")]
    [InlineData("/cards/{**Path}.png")]
    public void Catch_all_with_a_suffix_fails_fast_with_guidance(string pattern)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new BevelRouteTemplate(pattern));
        Assert.Contains("catch-all", ex.Message);
        Assert.Contains("{*Path}", ex.Message);
        using var app = Build();
        Assert.Throws<InvalidOperationException>(() =>
            app.MapStaticItems<Card>(pattern, (Cards c) => c.Items, (_, _, _) => Task.FromResult(Results.Empty)));
    }
}
