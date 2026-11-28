using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

public sealed record OrphanItem(string Slug);

public sealed class SiteLinksTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-links-{Guid.NewGuid():N}");

    public SiteLinksTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private (WebApplication App, ISiteLinks Links, IServiceScope Scope) Build(Action<WebApplication> map)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o => o.IsDevelopment = true);
        var app = builder.Build();
        map(app);
        var scope = app.Services.CreateScope();
        return (app, scope.ServiceProvider.GetRequiredService<ISiteLinks>(), scope);
    }

    /// <summary>Simulates the exporter: route sets are expanded up front so links can validate without blocking.</summary>
    private static async Task ActivateExport(WebApplication app, IServiceScope scope)
    {
        var known = new Dictionary<BevelEndpointRegistration, HashSet<string>>();
        foreach (var r in app.Services.GetRequiredService<BevelEndpointRegistry>().Registrations)
            known[r] = (await r.ExpandAsync(scope.ServiceProvider, TestContext.Current.CancellationToken))
                .Select(e => e.Route).ToHashSet();
        scope.ServiceProvider.GetRequiredService<BevelExportState>().Activate(known);
    }

    private static void MapBasic(WebApplication app)
    {
        app.MapStatic<TestHomePage>("/about");
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
    }

    [Fact]
    public async Task To_Item_UsesSingleMapping()
    {
        var (app, links, scope) = Build(MapBasic);
        using var _ = scope;
        await using var __ = app;
        Assert.Equal("/posts/second", links.To(new TestArticleStore().Articles[1]));
    }

    [Fact]
    public async Task To_Item_Ambiguous_Throws()
    {
        var (app, links, scope) = Build(a =>
        {
            MapBasic(a);
            a.MapStatic<TestOtherPage>("/other/{Slug}", (TestArticleStore s) => s.Articles);
        });
        using var _ = scope;
        await using var __ = app;
        var item = new TestArticleStore().Articles[0];
        var ex = Assert.Throws<InvalidOperationException>(() => links.To(item));
        Assert.Contains("Links.To<TPage>(item)", ex.Message);
        Assert.Contains("/posts/{Slug}", ex.Message);
        Assert.Contains("/other/{Slug}", ex.Message);
        Assert.Equal("/other/first", links.To<TestOtherPage>(item));
        Assert.Equal("/posts/first", links.To<TestPostPage>(item));
    }

    [Fact]
    public async Task To_Item_NoMapping_Throws()
    {
        var (app, links, scope) = Build(MapBasic);
        using var _ = scope;
        await using var __ = app;
        var ex = Assert.Throws<InvalidOperationException>(() => links.To(new OrphanItem("x")));
        Assert.Contains("OrphanItem", ex.Message);
        Assert.Contains("app.MapStatic<TPage>(", ex.Message);
    }

    [Fact]
    public async Task To_RouteValues_ValidatedAgainstKnownPages()
    {
        var (app, links, scope) = Build(MapBasic);
        using var _ = scope;
        await using var __ = app;
        await ActivateExport(app, scope);
        Assert.Equal("/posts/third", links.To<TestPostPage>(new { Slug = "third" }));
        Assert.Equal("/posts/third", links.To<TestPostPage>(new Dictionary<string, object?> { ["Slug"] = "third" }));

        var ex = Assert.Throws<InvalidOperationException>(() => links.To<TestPostPage>(new { Slug = "nope" }));
        Assert.Contains("/posts/nope", ex.Message);
        Assert.Contains("/posts/first", ex.Message);

        var missing = Assert.Throws<InvalidOperationException>(() => links.To<TestPostPage>(new { Other = 1 }));
        Assert.Contains("Slug", missing.Message);
    }

    [Fact]
    public async Task To_StaticPage()
    {
        var (app, links, scope) = Build(MapBasic);
        using var _ = scope;
        await using var __ = app;
        Assert.Equal("/about", links.To<TestHomePage>());
        var ex = Assert.Throws<InvalidOperationException>(() => links.To<TestPostPage>());
        Assert.Contains("collection", ex.Message);
        Assert.Throws<InvalidOperationException>(() => links.To<TestPagedPage>());
    }

    [Fact]
    public async Task GeneratedLinks_EqualExportedRoutes_ForEveryCollectionPage()
    {
        var (app, links, scope) = Build(MapBasic);
        using var _ = scope;
        await using var __ = app;
        var store = app.Services.GetRequiredService<TestArticleStore>();
        var exported = (await app.Services.GetRequiredService<BevelEndpointRegistry>()
            .GetAllRoutesAsync(app.Services, TestContext.Current.CancellationToken)).ToHashSet();

        foreach (var article in store.Articles)
        {
            Assert.Contains(links.To(article), exported);
            Assert.Equal(links.To(article), links.To<TestPostPage>(new { article.Slug }));
        }
    }
}
