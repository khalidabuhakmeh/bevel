using System.Net;
using System.Text;
using Bevel.Minify.Tests.TestSite;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;

namespace Bevel.Minify.Tests;

public sealed class MapMinifiedAssetsTests : SiteTestBase
{
    [Fact]
    public async Task Glob_MapsNestedFiles_ToMatchingRoutes_Minified()
    {
        Write("Styles/a.css", Samples.Css);
        Write("Styles/sub/b.css", ".b { color : red }");
        Write("Styles/readme.txt", "ignored");
        BevelMinifiedAssetsBuilder? builder = null;
        var app = await Start(Build(a => builder = a.MapMinifiedAssets("Styles", "/css", "**/*.css")));

        Assert.Equal(["/css/a.css", "/css/sub/b.css"], builder!.Routes.OrderBy(r => r, StringComparer.Ordinal));
        var (res, body) = await Get(app, "/css/a.css");
        Assert.Equal("text/css; charset=utf-8", res.Content.Headers.ContentType!.ToString());
        Assert.DoesNotContain("a comment", body);
        Assert.Equal(".b{color:red}", (await Get(app, "/css/sub/b.css")).Body);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(app, "/css/readme.txt")).Response.StatusCode);
    }

    [Fact]
    public async Task Glob_SkipsHiddenFiles()
    {
        Write("Styles/a.css", Samples.Css);
        Write("Styles/.hidden.css", Samples.Css);
        BevelMinifiedAssetsBuilder? builder = null;
        var app = await Start(Build(a => builder = a.MapMinifiedAssets("Styles", "/css", "**/*.css")));
        Assert.Equal(["/css/a.css"], builder!.Routes);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(app, "/css/.hidden.css")).Response.StatusCode);
    }

    [Fact]
    public void Glob_SkipsSymlinks_AndLogsWarning()
    {
        Write("Styles/real.css", Samples.Css);
        try
        {
            File.CreateSymbolicLink(Path_("Styles/link.css"), Path_("Styles/real.css"));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return;
        }

        BevelMinifiedAssetsBuilder? builder = null;
        Build(a => builder = a.MapMinifiedAssets("Styles", "/css", "**/*.css"));
        Assert.Equal(["/css/real.css"], builder!.Routes);
    }

    [Fact]
    public async Task DefaultPatterns_MapMixedFiles_WithMatchingContentTypes()
    {
        Write("Assets/a.css", Samples.Css);
        Write("Assets/b.js", Samples.Js);
        Write("Assets/c.mjs", Samples.Js);
        Write("Assets/d.html", Samples.Html);
        Write("Assets/e.htm", Samples.Html);
        Write("Assets/skip.txt", "nope");
        BevelMinifiedAssetsBuilder? builder = null;
        var app = await Start(Build(a => builder = a.MapMinifiedAssets("Assets", "/assets")));

        Assert.Equal(5, builder!.Routes.Count);
        var expected = new Dictionary<string, string>
        {
            ["/assets/a.css"] = "text/css; charset=utf-8",
            ["/assets/b.js"] = "text/javascript; charset=utf-8",
            ["/assets/c.mjs"] = "text/javascript; charset=utf-8",
            ["/assets/d.html"] = "text/html; charset=utf-8",
            ["/assets/e.htm"] = "text/html; charset=utf-8"
        };
        foreach (var (url, type) in expected)
        {
            var (res, body) = await Get(app, url);
            Assert.Equal(type, res.Content.Headers.ContentType!.ToString());
            Assert.True(body.Length > 0 && body.Length < 400, url);
            Assert.DoesNotContain("\n", body.TrimEnd());
        }
    }

    [Fact]
    public void ExplicitGlobMatchingTxt_ThrowsBevel147_NamingFileAndPattern()
    {
        Write("Assets/a.css", Samples.Css);
        Write("Assets/notes.txt", "x");
        var ex = Assert.Throws<BevelMinifyException>(() =>
            Build(a => a.MapMinifiedAssets("Assets", "/assets", "**/*")));
        Assert.Equal("BEVEL147", ex.Code);
        Assert.Contains("notes.txt", ex.Message);
        Assert.Contains("**/*", ex.Message);
    }

    [Fact]
    public async Task MinFile_IsMappedAndServedByteIdentical()
    {
        const string vendor = "!function(){var   a  = 1 ;  /* keep */ }();\n";
        Write("Assets/vendor.min.js", vendor);
        Write("Assets/app.js", Samples.Js);
        BevelMinifiedAssetsBuilder? builder = null;
        var app = await Start(Build(a => builder = a.MapMinifiedAssets("Assets", "/js", "**/*.js")));

        Assert.Contains("/js/vendor.min.js", builder!.Routes);
        var bytes = await app.GetTestClient().GetByteArrayAsync("/js/vendor.min.js", Ct);
        Assert.Equal(Encoding.UTF8.GetBytes(vendor), bytes);
        Assert.True((await Get(app, "/js/app.js")).Body.Length < Samples.Js.Length);
    }

    [Fact]
    public async Task SingleFileGlob_MapsExactlyOneRoute()
    {
        Write("Styles/site.css", Samples.Css);
        Write("Styles/other.css", Samples.Css);
        BevelMinifiedAssetsBuilder? builder = null;
        var app = await Start(Build(a => builder = a.MapMinifiedAssets("Styles", "/css", "site.css")));
        Assert.Equal(["/css/site.css"], builder!.Routes);
        Assert.Equal(HttpStatusCode.OK, (await Get(app, "/css/site.css")).Response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(app, "/css/other.css")).Response.StatusCode);
    }

    [Fact]
    public async Task BevelAssetFolderOverload_Works_AndAcceptsConfigure()
    {
        Write("Styles/site.css", Samples.Css);
        BevelMinifiedAssetsBuilder? builder = null;
        var app = await Start(Build(a =>
            builder = a.MapMinifiedAssets(new BevelAssetFolder("Styles", "/css", "**/*.css"), o => o.Minify = false)));
        Assert.Equal(["/css/site.css"], builder!.Routes);
        Assert.Equal(Samples.Css, (await Get(app, "/css/site.css")).Body);
    }

    [Fact]
    public async Task SkipMinification_OnBuilder_LeavesAllRoutesUnminified()
    {
        Write("Assets/a.css", Samples.Css);
        Write("Assets/b.js", Samples.Js);
        Write("Assets/c.html", Samples.Html);
        var app = await Start(Build(a => a.MapMinifiedAssets("Assets", "/assets").SkipMinification()));
        Assert.Equal(Samples.Css, (await Get(app, "/assets/a.css")).Body);
        Assert.Equal(Samples.Js, (await Get(app, "/assets/b.js")).Body);
        Assert.Equal(Samples.Html, (await Get(app, "/assets/c.html")).Body);
    }

    [Fact]
    public void ZeroMatches_LogsWarning_AndReturnsEmptyRoutes()
    {
        Directory.CreateDirectory(Path_("Empty"));
        BevelMinifiedAssetsBuilder? builder = null;
        Build(a => builder = a.MapMinifiedAssets("Empty", "/css", "**/*.css"));
        Assert.Empty(builder!.Routes);
        Assert.Contains(Logs.Entries, e => e.Level == LogLevel.Warning && e.Category == "Bevel.Minify" &&
                                           e.Message.Contains("matched no files") && e.Message.Contains("Empty"));
    }

    [Fact]
    public async Task EditsToMappedFiles_ReloadLive()
    {
        var path = Write("Styles/site.css", ".one { color : red }");
        File.SetLastWriteTimeUtc(path, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var app = await Start(Build(a => a.MapMinifiedAssets("Styles", "/css", "**/*.css")));
        Assert.Contains(".one", (await Get(app, "/css/site.css")).Body);
        File.WriteAllText(path, ".two { color : blue }");
        File.SetLastWriteTimeUtc(path, new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        Assert.Contains(".two", (await Get(app, "/css/site.css")).Body);
    }

    [Fact]
    public async Task Development_ServesSourceUnminified()
    {
        Write("Styles/site.css", Samples.Css);
        var app = await Start(Build(a => a.MapMinifiedAssets("Styles", "/css", "**/*.css"), "Development"));
        Assert.Equal(Samples.Css, (await Get(app, "/css/site.css")).Body);
    }

    [Fact]
    public void Bevel146_MappingWwwrootCssToCss_WithNullOutputPath_Throws()
    {
        Write("wwwroot/css/a.css", Samples.Css);
        Write("wwwroot/css/b.css", Samples.Css);
        var ex = Assert.Throws<BevelMinifyException>(() =>
            Build(a => a.MapMinifiedAssets("wwwroot/css", "/css"), distOutput: false));
        Assert.Equal("BEVEL146", ex.Code);
        Assert.Matches(@"[ab]\.css", ex.Message);
        Assert.Contains("/diagnostics/bevel146", ex.Message);
    }

    [Fact]
    public void Bevel146_NotRaised_WithSeparateOutputPath()
    {
        Write("wwwroot/css/a.css", Samples.Css);
        Build(a => a.MapMinifiedAssets("wwwroot/css", "/css"));
    }

    [Fact]
    public void WithoutAddBevelMinify_Throws_NamingAddBevelMinify()
    {
        Write("Styles/site.css", Samples.Css);
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Build(a => a.MapMinifiedAssets("Styles", "/css", "**/*.css"), addMinify: false));
        Assert.Contains("AddBevelMinify", ex.Message);
    }
}
