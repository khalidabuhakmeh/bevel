using Bevel.Minify.Tests.TestSite;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Bevel.Minify.Tests;

/// <summary>The HTML matrix: rendered pages, <c>BevelMinifyResults.Html</c>, and disk-mapped/copied <c>.html</c>.</summary>
public sealed class RenderedHtmlMinifyTests : SiteTestBase
{
    private const string Source = "<!DOCTYPE html>\n<html>\n<head>\n    <title>T</title>\n</head>\n<body>\n    <!-- dev comment -->\n    <a href=\"/about\">About</a>\n    <p>\n        Hello      world\n    </p>\n</body>\n</html>\n";

    private static bool IsMinified(string html) =>
        !html.Contains("dev comment") && !html.Contains("\n    ") && html.Contains("</body>") &&
        html.Contains("Hello world");

    private static bool IsUnminified(string html) =>
        html.Contains("<!-- dev comment -->") && html.Contains("Hello      world");

    private void MapAll(WebApplication app)
    {
        app.MapStatic<TestSite.MinPage>("/page");
        app.MapStatic("/html", () => BevelResults.Html(Source));
        app.MapStatic("/min", () => BevelMinifyResults.Html(Source));
        app.MapMinifiedFile("/legacy.html", "Pages/legacy.html");
        app.MapMinifiedAssets("Pages", "/assets", "**/*.html");
    }

    private void WriteLegacy() => Write("Pages/legacy.html", Source);

    [Theory]
    [InlineData("/html")]
    [InlineData("/min")]
    [InlineData("/legacy.html")]
    [InlineData("/assets/legacy.html")]
    public async Task Production_MinifiesEveryHtmlPath_AndKeepsBodyClose(string url)
    {
        WriteLegacy();
        var app = await Start(Build(MapAll));
        var (res, body) = await Get(app, url);
        Assert.Equal(200, (int)res.StatusCode);
        Assert.Equal("text/html; charset=utf-8", res.Content.Headers.ContentType!.ToString());
        Assert.True(IsMinified(body), body);
        Assert.Equal(body.Length, (await res.Content.ReadAsByteArrayAsync(Ct)).Length); // ASCII only
    }

    [Fact]
    public async Task Production_RenderedRazorComponent_IsMinified_AndKeepsBodyClose()
    {
        WriteLegacy();
        var app = await Start(Build(MapAll));
        var (_, body) = await Get(app, "/page");
        Assert.DoesNotContain("a developer comment", body);
        Assert.Contains("</body>", body);
        Assert.Contains("</html>", body);
        Assert.Contains("  keep   this\n   spacing  ", body); // <pre> intact
        Assert.Contains("Hello razor", body);
    }

    [Theory]
    [InlineData("/html")]
    [InlineData("/min")]
    [InlineData("/legacy.html")]
    [InlineData("/assets/legacy.html")]
    public async Task Development_LeavesEveryHtmlPathUnminified(string url)
    {
        WriteLegacy();
        var app = await Start(Build(MapAll, "Development"));
        var (_, body) = await Get(app, url);
        Assert.True(IsUnminified(body), body);
    }

    [Fact]
    public async Task Development_RazorComponent_IsUnminified()
    {
        WriteLegacy();
        var app = await Start(Build(MapAll, "Development"));
        var (_, body) = await Get(app, "/page");
        Assert.Contains("Hello       razor", body);
        Assert.Contains("<!-- a developer comment -->", body);
    }

    [Theory]
    [InlineData("/page")]
    [InlineData("/html")]
    [InlineData("/min")]
    [InlineData("/legacy.html")]
    public async Task DevelopmentWithMinifyInDevelopment_Minifies_AndStillInjectsToolbar_OnRenderedPages(string url)
    {
        WriteLegacy();
        var app = await Start(Build(MapAll, "Development", minify: o => o.MinifyInDevelopment = true));
        var (_, body) = await Get(app, url);
        Assert.DoesNotContain("dev comment", body);
        Assert.DoesNotContain("developer comment", body);
        Assert.Contains("</body>", body);

        var withPeer = await GetWithPeer(app, url);
        // Rendered pages and result helpers go through the DevTools pipeline; the toolbar must survive minification.
        Assert.Contains("data-bevel-devtools", withPeer);
        Assert.DoesNotContain("dev comment", withPeer);
        Assert.True(withPeer.IndexOf("data-bevel-devtools", StringComparison.Ordinal) <
                    withPeer.LastIndexOf("</body>", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Development_WithoutMinifyInDevelopment_StillInjectsToolbar_Unminified()
    {
        WriteLegacy();
        var app = await Start(Build(MapAll, "Development"));
        var body = await GetWithPeer(app, "/html");
        Assert.Contains("data-bevel-devtools", body);
        Assert.Contains("<!-- dev comment -->", body);
    }

    [Fact]
    public async Task Export_MinifiesAllThreeHtmlPaths_EvenInDevelopment()
    {
        WriteLegacy();
        Write("wwwroot/copied.html", Source);
        var app = Build(MapAll, "Development");
        await app.ExportStaticSiteAsync(cancellationToken: Ct);

        Assert.True(IsMinified(File.ReadAllText(Dist("html/index.html"))));
        Assert.True(IsMinified(File.ReadAllText(Dist("min/index.html"))));
        Assert.True(IsMinified(File.ReadAllText(Dist("legacy.html"))));
        Assert.True(IsMinified(File.ReadAllText(Dist("assets/legacy.html"))));
        Assert.True(IsMinified(File.ReadAllText(Dist("copied.html"))));
        var page = File.ReadAllText(Dist("page/index.html"));
        Assert.DoesNotContain("a developer comment", page);
        Assert.Contains("</body>", page);
    }

    // ---- PathBase + link rewriting ----

    [Fact]
    public async Task PathBase_LinksStayPrefixed_AfterMinification_AndAreNotDoublePrefixed()
    {
        WriteLegacy();
        var app = await Start(Build(MapAll, minify: null, bevel: o =>
        {
            o.PathBase = "/repo";
            o.RewriteHtmlLinks = true;
        }));

        foreach (var url in new[] { "/html", "/min", "/legacy.html", "/page" })
        {
            var (_, body) = await Get(app, url);
            Assert.Contains("href=\"/repo/about\"", body);
            Assert.DoesNotContain("/repo/repo", body);
            Assert.DoesNotContain("<!--", body);
            Assert.Contains("</body>", body);
        }
    }

    [Fact]
    public async Task PathBase_OnExport_LinksStayPrefixed()
    {
        WriteLegacy();
        var app = Build(MapAll, bevel: o =>
        {
            o.PathBase = "/repo";
            o.RewriteHtmlLinks = true;
        });
        await app.ExportStaticSiteAsync(cancellationToken: Ct);
        foreach (var file in new[] { "html/index.html", "min/index.html", "legacy.html", "page/index.html" })
        {
            var text = File.ReadAllText(Dist(file));
            Assert.Contains("href=\"/repo/about\"", text);
            Assert.DoesNotContain("/repo/repo", text);
        }
    }

    // ---- opt-outs ----

    [Fact]
    public async Task SkipMinification_OnEndpoint_LeavesResponseUnminified()
    {
        WriteLegacy();
        var app = await Start(Build(a =>
        {
            a.MapStatic("/html", () => BevelResults.Html(Source)).SkipMinification();
            a.MapStatic("/other", () => BevelResults.Html(Source));
            a.MapStatic("/min", () => BevelMinifyResults.Html(Source)).SkipMinification();
            a.MapStatic<TestSite.MinPage>("/page").SkipMinification();
            a.MapMinifiedFile("/legacy.html", "Pages/legacy.html").SkipMinification();
        }));

        Assert.True(IsUnminified((await Get(app, "/html")).Body));
        Assert.True(IsMinified((await Get(app, "/other")).Body));
        Assert.True(IsUnminified((await Get(app, "/min")).Body));
        Assert.Contains("<!-- a developer comment -->", (await Get(app, "/page")).Body);
        Assert.True(IsUnminified((await Get(app, "/legacy.html")).Body));
    }

    [Fact]
    public async Task SkipMinification_OnRouteGroup_LeavesGroupMembersUnminified()
    {
        var app = await Start(Build(a =>
        {
            var skipped = a.MapGroup("/raw").SkipMinification();
            skipped.MapStatic("/a", () => BevelResults.Html(Source));
            skipped.MapStatic("/b", () => BevelResults.Html(Source));
            a.MapStatic("/c", () => BevelResults.Html(Source));
        }));

        Assert.True(IsUnminified((await Get(app, "/raw/a")).Body));
        Assert.True(IsUnminified((await Get(app, "/raw/b")).Body));
        Assert.True(IsMinified((await Get(app, "/c")).Body));
    }

    [Fact]
    public async Task HtmlFalse_DisablesHtml_ButCssAndJsStillMinify()
    {
        WriteLegacy();
        var app = await Start(Build(a =>
        {
            a.MapStatic("/html", () => BevelResults.Html(Source));
            a.MapStatic("/css", () => BevelResults.Text(Samples.Css, "text/css; charset=utf-8"));
            a.MapStatic("/js", () => BevelResults.Text(Samples.Js, "text/javascript; charset=utf-8"));
            a.MapMinifiedFile("/legacy.html", "Pages/legacy.html");
        }, minify: o => o.Html = false));

        Assert.True(IsUnminified((await Get(app, "/html")).Body));
        Assert.True(IsUnminified((await Get(app, "/legacy.html")).Body));
        var css = (await Get(app, "/css")).Body;
        Assert.True(css.Length < Samples.Css.Length);
        Assert.DoesNotContain("a comment", css);
        var js = (await Get(app, "/js")).Body;
        Assert.True(js.Length < Samples.Js.Length);
        Assert.DoesNotContain("// comment", js);
    }

    [Fact]
    public async Task NonMinifiableContentTypes_AreLeftAlone()
    {
        const string json = "{ \"a\" :   1 }";
        var app = await Start(Build(a => a.MapStatic("/data", () => BevelResults.Text(json, "application/json"))));
        Assert.Equal(json, (await Get(app, "/data")).Body);
    }
}
