using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

public sealed class RouteLinkTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-routelink-{Guid.NewGuid():N}");

    public RouteLinkTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(string pathBase, BevelOutputStyle style = BevelOutputStyle.DirectoryIndex)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
            o.PathBase = pathBase;
            o.OutputStyle = style;
        });
        var app = builder.Build();
        app.MapStatic<TestHomePage>("/");
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        app.MapStatic("/calendar.ics", () => BevelResults.Text("x", "text/calendar"));
        app.MapStatic("/about", () => BevelResults.Html("about"));
        app.MapStatic("/hidden.txt", () => BevelResults.Text("x")).ExcludeFromStaticExport();
        return app;
    }

    [Fact]
    public async Task Route_AppliesPathBase()
    {
        await using var app = Build("/bevel");
        using var scope = app.Services.CreateScope();
        var links = scope.ServiceProvider.GetRequiredService<ISiteLinks>();
        Assert.Equal("/bevel/calendar.ics", links.Route("/calendar.ics"));
        Assert.Equal("/bevel/calendar.ics", links.Route("calendar.ics"));
        Assert.Equal("/bevel/about", links.Route("/about/"));
        Assert.Equal("/bevel/", links.Route("/"));
    }

    [Fact]
    public async Task Route_WithoutPathBase_IsUnprefixed_AndFlatHtmlShapesPages()
    {
        await using var app = Build("", BevelOutputStyle.FlatHtml);
        using var scope = app.Services.CreateScope();
        var links = scope.ServiceProvider.GetRequiredService<ISiteLinks>();
        Assert.Equal("/calendar.ics", links.Route("/calendar.ics"));
        Assert.Equal("/about.html", links.Route("/about"));
    }

    [Fact]
    public async Task Route_UnknownRoute_ThrowsListingKnownRoutes()
    {
        await using var app = Build("/bevel");
        using var scope = app.Services.CreateScope();
        var links = scope.ServiceProvider.GetRequiredService<ISiteLinks>();
        var ex = Assert.Throws<InvalidOperationException>(() => links.Route("/calender.ics"));
        Assert.Contains("/calender.ics", ex.Message);
        Assert.Contains("/calendar.ics", ex.Message);
        // Token routes are not single routes; the message points at them being excluded from Route.
        Assert.Throws<InvalidOperationException>(() => links.Route("/posts/{Slug}"));
    }

    [Fact]
    public async Task Route_LinkToRouteExcludedFromExport_FailsTheExport()
    {
        var dist = Path.Combine(_root, "dist");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = dist;
        });
        await using var app = builder.Build();
        app.MapStatic("/hidden.txt", () => BevelResults.Text("x")).ExcludeFromStaticExport();
        app.MapStatic("/", (ISiteLinks links) => BevelResults.Html($"<a href=\"{links.Route("/hidden.txt")}\">x</a>"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("excluded", ex.Message);
    }
}
