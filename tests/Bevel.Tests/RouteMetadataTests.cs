using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

public sealed class RouteMetadataTests
{
    private static WebApplication Build()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
        });
        var app = builder.Build();
        app.MapStatic<TestHomePage>("/about");
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        app.MapStaticPaged<TestPagedPage>("/archive/page/{PageNumber}", (TestArticleStore s) => s.Articles, 2, true,
            "/archive");
        app.MapStatic("/rss.xml", () => BevelResults.Xml("<a/>"));
        app.MapStatic("/data.json", () => BevelResults.Json(new { ok = true }));
        app.MapStatic("/hidden", () => BevelResults.Html("x")).ExcludeFromStaticExport();
        return app;
    }

    [Fact]
    public async Task GetRoutesAsync_ReportsKindsContentTypesAndItems()
    {
        await using var app = Build();
        var registry = app.Services.GetRequiredService<BevelEndpointRegistry>();
        var routes = await registry.GetRoutesAsync(app.Services, TestContext.Current.CancellationToken);
        var byPath = routes.ToDictionary(r => r.Path);

        var about = byPath["/about"];
        Assert.True(about.IsPage);
        Assert.True(about.IsExported);
        Assert.Equal("text/html", about.ContentType);
        Assert.Equal(typeof(TestHomePage), about.PageType);
        Assert.Null(about.ItemType);
        Assert.Null(about.Item);

        var post = byPath["/posts/first"];
        Assert.True(post.IsPage);
        Assert.Equal(typeof(TestBlogArticle), post.ItemType);
        Assert.Equal("first", Assert.IsType<TestBlogArticle>(post.Item).Slug);
        Assert.Equal(3, routes.Count(r => r.Path.StartsWith("/posts/")));

        // Paged: root reported once, page 1 not duplicated.
        Assert.Single(routes, r => r.Path == "/archive");
        Assert.True(byPath["/archive"].IsPage);
        Assert.IsAssignableFrom<BevelPagedResult<TestBlogArticle>>(byPath["/archive"].Item);
        Assert.True(byPath.ContainsKey("/archive/page/2"));
        Assert.False(byPath.ContainsKey("/archive/page/1"));

        var rss = byPath["/rss.xml"];
        Assert.False(rss.IsPage);
        Assert.Null(rss.PageType);
        Assert.Contains("xml", rss.ContentType);
        Assert.Equal("application/json", byPath["/data.json"].ContentType);

        // Aliases never appear as routes.
        Assert.DoesNotContain(routes, r => r.Path.EndsWith("index.html") || r.Path.EndsWith("/about.html"));
    }

    [Fact]
    public async Task GetRoutesAsync_IncludesExcludedRoutes_AndGetAllRoutesIsUnchanged()
    {
        await using var app = Build();
        var registry = app.Services.GetRequiredService<BevelEndpointRegistry>();
        var ct = TestContext.Current.CancellationToken;
        var routes = await registry.GetRoutesAsync(app.Services, ct);

        Assert.False(Assert.Single(routes, r => r.Path == "/hidden").IsExported);
        var all = await registry.GetAllRoutesAsync(app.Services, ct);
        Assert.DoesNotContain("/hidden", all);
        Assert.Equal(all.Order(), routes.Where(r => r.IsExported).Select(r => r.Path).Order());
    }
}
