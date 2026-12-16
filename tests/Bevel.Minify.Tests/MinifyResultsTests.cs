using System.Net;
using Bevel.Minify.Tests.TestSite;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;

namespace Bevel.Minify.Tests;

public sealed class MinifyResultsTests : SiteTestBase
{
    // ---- string helpers ----

    [Fact]
    public async Task StringHelpers_ReturnMinifiedContent_WithCorrectContentTypes()
    {
        var app = await Start(Build(a =>
        {
            a.MapStatic("/c", () => BevelMinifyResults.Css(Samples.Css));
            a.MapStatic("/j", () => BevelMinifyResults.Js(Samples.Js));
            a.MapStatic("/h", () => BevelMinifyResults.Html(Samples.Html));
            a.MapStatic("/m", () => BevelMinifyResults.Minified(Samples.Css, BevelMinifyFormat.Css));
        }));

        var (css, cssBody) = await Get(app, "/c");
        Assert.Equal("text/css; charset=utf-8", css.Content.Headers.ContentType!.ToString());
        Assert.DoesNotContain("a comment", cssBody);
        Assert.True(cssBody.Length < Samples.Css.Length);

        var (js, jsBody) = await Get(app, "/j");
        Assert.Equal("text/javascript; charset=utf-8", js.Content.Headers.ContentType!.ToString());
        Assert.True(jsBody.Length < Samples.Js.Length);

        var (html, htmlBody) = await Get(app, "/h");
        Assert.Equal("text/html; charset=utf-8", html.Content.Headers.ContentType!.ToString());
        Assert.Contains("</body>", htmlBody);
        Assert.DoesNotContain("gone", htmlBody);

        Assert.Equal(cssBody, (await Get(app, "/m")).Body);
    }

    [Fact]
    public async Task StringHelpers_ExplicitMinifyFlag_OverridesEnvironment()
    {
        var app = await Start(Build(a =>
        {
            a.MapStatic("/forced", () => BevelMinifyResults.Css(Samples.Css, minify: true));
            a.MapStatic("/off", () => BevelMinifyResults.Css(Samples.Css, minify: false));
        }, "Development"));
        Assert.DoesNotContain("a comment", (await Get(app, "/forced")).Body);
        Assert.Equal(Samples.Css, (await Get(app, "/off")).Body);
    }

    [Fact]
    public async Task StringHelpers_Development_AreUnminified()
    {
        var app = await Start(Build(a => a.MapStatic("/c", () => BevelMinifyResults.Css(Samples.Css)), "Development"));
        Assert.Equal(Samples.Css, (await Get(app, "/c")).Body);
    }

    [Fact]
    public void StringHelpers_NullContent_Throws() =>
        Assert.Throws<ArgumentNullException>(() => BevelMinifyResults.Css(null!));

    // ---- File / Files ----

    [Fact]
    public async Task File_DetectsFormatFromExtension()
    {
        Write("Styles/site.css", Samples.Css);
        Write("Scripts/app.mjs", Samples.Js);
        Write("Pages/p.htm", Samples.Html);
        var app = await Start(Build(a =>
        {
            a.MapStatic("/c", () => BevelMinifyResults.File("Styles/site.css"));
            a.MapStatic("/j", () => BevelMinifyResults.File("Scripts/app.mjs"));
            a.MapStatic("/h", () => BevelMinifyResults.File("Pages/p.htm"));
        }));

        var (c, cb) = await Get(app, "/c");
        Assert.Equal("text/css; charset=utf-8", c.Content.Headers.ContentType!.ToString());
        Assert.DoesNotContain("a comment", cb);
        var (j, jb) = await Get(app, "/j");
        Assert.Equal("text/javascript; charset=utf-8", j.Content.Headers.ContentType!.ToString());
        Assert.True(jb.Length < Samples.Js.Length);
        var (h, hb) = await Get(app, "/h");
        Assert.Equal("text/html; charset=utf-8", h.Content.Headers.ContentType!.ToString());
        Assert.Contains("</body>", hb);
    }

    [Fact]
    public void File_UnknownExtension_ThrowsBevel147()
    {
        var ex = Assert.Throws<BevelMinifyException>(() => BevelMinifyResults.File("notes.txt"));
        Assert.Equal("BEVEL147", ex.Code);
        Assert.Contains("notes.txt", ex.Message);
        Assert.Contains("/diagnostics/bevel147", ex.Message);
    }

    [Fact]
    public async Task Files_CssAndJsBundles_PreserveOrder()
    {
        Write("Styles/a.css", ".first { color : red }");
        Write("Styles/b.css", ".second { color : blue }");
        Write("Styles/c.css", ".third { color : green }");
        Write("Scripts/a.js", "var   first = 1 ;");
        Write("Scripts/b.js", "var   second = 2 ;");
        var app = await Start(Build(a =>
        {
            a.MapStatic("/css", () => BevelMinifyResults.Files(BevelMinifyFormat.Css,
                ["Styles/c.css", "Styles/a.css", "Styles/b.css"]));
            a.MapStatic("/js", () => BevelMinifyResults.Files(BevelMinifyFormat.JavaScript,
                ["Scripts/b.js", "Scripts/a.js"]));
        }));

        var css = (await Get(app, "/css")).Body;
        Assert.True(css.IndexOf("third", StringComparison.Ordinal) < css.IndexOf("first", StringComparison.Ordinal));
        Assert.True(css.IndexOf("first", StringComparison.Ordinal) < css.IndexOf("second", StringComparison.Ordinal));
        var js = (await Get(app, "/js")).Body;
        Assert.True(js.IndexOf("second", StringComparison.Ordinal) < js.IndexOf("first", StringComparison.Ordinal));
    }

    [Fact]
    public void Files_HtmlBundleOfMoreThanOne_ThrowsArgumentException() =>
        Assert.Throws<ArgumentException>(() =>
            BevelMinifyResults.Files(BevelMinifyFormat.Html, ["a.html", "b.html"]));

    [Fact]
    public void Files_EmptyList_ThrowsArgumentException() =>
        Assert.Throws<ArgumentException>(() => BevelMinifyResults.Files(BevelMinifyFormat.Css, []));

    [Fact]
    public async Task Files_SingleHtml_IsAllowed()
    {
        Write("Pages/p.html", Samples.Html);
        var app = await Start(Build(a =>
            a.MapStatic("/h", () => BevelMinifyResults.Files(BevelMinifyFormat.Html, ["Pages/p.html"]))));
        Assert.DoesNotContain("gone", (await Get(app, "/h")).Body);
    }

    // ---- unsafe sources ----

    [Fact]
    public async Task MissingFile_Throws_NamingThePath()
    {
        var app = await Start(Build(a => a.MapStatic("/c", () => BevelMinifyResults.File("Styles/missing.css"))));
        var ex = await Assert.ThrowsAsync<FileNotFoundException>(() => Get(app, "/c"));
        Assert.Contains("missing.css", ex.Message);
    }

    [Fact]
    public async Task PathTraversal_IsRejected_NamingThePath()
    {
        var app = await Start(Build(a => a.MapStatic("/c", () => BevelMinifyResults.File("../outside.css"))));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Get(app, "/c"));
        Assert.Contains("../outside.css", ex.Message);
        Assert.Contains("outside the content root", ex.Message);
    }

    [Fact]
    public async Task Symlink_IsRejected_NamingThePath()
    {
        Write("Styles/real.css", Samples.Css);
        try
        {
            File.CreateSymbolicLink(Path_("Styles/link.css"), Path_("Styles/real.css"));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return; // symlinks not permitted on this machine
        }

        var app = await Start(Build(a => a.MapStatic("/c", () => BevelMinifyResults.File("Styles/link.css"))));
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => Get(app, "/c"));
        Assert.Contains("link.css", thrown.Message);
        Assert.Contains("symbolic link", thrown.Message);
    }

    [Fact]
    public async Task StringHelpers_RespectPerFormatOptions_UnlessForced()
    {
        var app = await Start(Build(a =>
        {
            a.MapStatic("/h", () => BevelMinifyResults.Html(Samples.Html));
            a.MapStatic("/c", () => BevelMinifyResults.Css(Samples.Css));
            a.MapStatic("/j", () => BevelMinifyResults.Js(Samples.Js));
            a.MapStatic("/hf", () => BevelMinifyResults.Html(Samples.Html, minify: true));
            a.MapStatic("/cf", () => BevelMinifyResults.Css(Samples.Css, minify: true));
            a.MapStatic("/jf", () => BevelMinifyResults.Js(Samples.Js, minify: true));
        }, minify: o => { o.Html = false; o.Css = false; o.JavaScript = false; }));
        Assert.Contains("gone", (await Get(app, "/h")).Body);
        Assert.Equal(Samples.Css, (await Get(app, "/c")).Body);
        Assert.Equal(Samples.Js, (await Get(app, "/j")).Body);
        Assert.DoesNotContain("gone", (await Get(app, "/hf")).Body);
        Assert.DoesNotContain("a comment", (await Get(app, "/cf")).Body);
        Assert.True((await Get(app, "/jf")).Body.Length < Samples.Js.Length);
    }

    [Fact]
    public async Task TwoRoutes_SameSource_DifferentOverrides_DoNotShareCache()
    {
        Write("Styles/site.css", Samples.Css);
        var app = await Start(Build(a =>
        {
            a.MapStatic("/none.css", () => BevelMinifyResults.File("Styles/site.css",
                o => o.ConfigureCss = c => c.CommentMode = NUglify.Css.CssComment.None));
            a.MapStatic("/all.css", () => BevelMinifyResults.File("Styles/site.css",
                o => o.ConfigureCss = c => c.CommentMode = NUglify.Css.CssComment.All));
        }));
        for (var i = 0; i < 2; i++)
        {
            var (r1, none) = await Get(app, "/none.css");
            var (r2, all) = await Get(app, "/all.css");
            Assert.DoesNotContain("a comment", none);
            Assert.Contains("a comment", all);
            Assert.NotEqual(r1.Headers.ETag, r2.Headers.ETag);
        }
    }

    // ---- live reload + ETag ----

    [Fact]
    public async Task EditedSource_ServesUpdatedMinifiedBytes_OnNextRequest()
    {
        var path = Write("Styles/site.css", ".one { color : red }");
        File.SetLastWriteTimeUtc(path, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var app = await Start(Build(a => a.MapStatic("/c", () => BevelMinifyResults.File("Styles/site.css"))));

        var first = (await Get(app, "/c")).Body;
        Assert.Contains(".one{color:red}", first);

        File.WriteAllText(path, ".two { color : blue }");
        File.SetLastWriteTimeUtc(path, new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        var second = (await Get(app, "/c")).Body;
        Assert.Contains(".two{color:blue}", second);
        Assert.DoesNotContain("one", second);
    }

    [Fact]
    public async Task UnchangedSource_ServesCachedBytes()
    {
        Write("Styles/site.css", Samples.Css);
        var app = await Start(Build(a => a.MapStatic("/c", () => BevelMinifyResults.File("Styles/site.css"))));
        var a1 = await Get(app, "/c");
        var a2 = await Get(app, "/c");
        Assert.Equal(a1.Body, a2.Body);
        Assert.Equal(a1.Response.Headers.ETag, a2.Response.Headers.ETag);
    }

    [Fact]
    public async Task IfNoneMatch_Returns304_OnLiveRequests_AndEtagChangesAfterEdit()
    {
        var path = Write("Styles/site.css", ".one { color : red }");
        File.SetLastWriteTimeUtc(path, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var app = await Start(Build(a => a.MapStatic("/c", () => BevelMinifyResults.File("Styles/site.css"))));

        var (res, _) = await Get(app, "/c");
        var etag = res.Headers.ETag!.ToString();
        Assert.StartsWith("W/\"", etag);

        var (notModified, body) = await Get(app, "/c", r => r.Headers.TryAddWithoutValidation("If-None-Match", etag));
        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
        Assert.Empty(body);

        var (star, _) = await Get(app, "/c", r => r.Headers.TryAddWithoutValidation("If-None-Match", "*"));
        Assert.Equal(HttpStatusCode.NotModified, star.StatusCode);

        File.WriteAllText(path, ".two { color : blue }");
        File.SetLastWriteTimeUtc(path, new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        var (changed, changedBody) = await Get(app, "/c", r => r.Headers.TryAddWithoutValidation("If-None-Match", etag));
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.NotEqual(etag, changed.Headers.ETag!.ToString());
        Assert.Contains(".two", changedBody);
    }

    [Fact]
    public async Task Export_WritesMinifiedFileBytes()
    {
        Write("Styles/site.css", Samples.Css);
        var app = Build(a => a.MapMinifiedCss("/css/site.css", "Styles/site.css"));
        await app.ExportStaticSiteAsync(cancellationToken: Ct);
        Assert.DoesNotContain("a comment", File.ReadAllText(Dist("css/site.css")));
    }

    // ---- built-in guards ----

    [Fact]
    public async Task FileResult_HeadRequest_HasLengthAndNoBody()
    {
        Write("Styles/site.css", Samples.Css);
        var app = await Start(Build(a => a.MapStatic("/c", () => BevelMinifyResults.File("Styles/site.css"))));
        var res = await app.GetTestClient().SendAsync(new HttpRequestMessage(HttpMethod.Head, "/c"), Ct);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(res.Content.Headers.ContentLength > 0);
        Assert.Empty(await res.Content.ReadAsByteArrayAsync(Ct));
    }
}
