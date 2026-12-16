using Bevel.Minify.Tests.TestSite;
using Microsoft.AspNetCore.Builder;

namespace Bevel.Minify.Tests;

public sealed class MapMinifiedFileTests : SiteTestBase
{
    private const string CssType = "text/css; charset=utf-8";
    private const string JsType = "text/javascript; charset=utf-8";
    private const string HtmlType = "text/html; charset=utf-8";

    [Fact]
    public async Task MapMinifiedFile_DetectsFormat_ForCssJsAndHtml()
    {
        Write("Src/a.css", Samples.Css);
        Write("Src/a.js", Samples.Js);
        Write("Src/a.mjs", Samples.Js);
        Write("Src/a.html", Samples.Html);
        var app = await Start(Build(a =>
        {
            a.MapMinifiedFile("/x/a.css", "Src/a.css");
            a.MapMinifiedFile("/x/a.js", "Src/a.js");
            a.MapMinifiedFile("/x/a.mjs", "Src/a.mjs");
            a.MapMinifiedFile("/x/a.html", "Src/a.html");
        }));

        foreach (var (url, type) in new[]
                 {
                     ("/x/a.css", CssType), ("/x/a.js", JsType), ("/x/a.mjs", JsType), ("/x/a.html", HtmlType)
                 })
        {
            var (res, body) = await Get(app, url);
            Assert.Equal(type, res.Content.Headers.ContentType!.ToString());
            Assert.DoesNotContain("\n", body.TrimEnd());
        }
    }

    [Fact]
    public async Task MapMinifiedFile_Html_ReturnsMinifiedHtml_KeepingBodyClose()
    {
        Write("Pages/legacy.html", Samples.Html);
        var app = await Start(Build(a => a.MapMinifiedFile("/about/legacy.html", "Pages/legacy.html")));
        var (res, body) = await Get(app, "/about/legacy.html");
        Assert.Equal(HtmlType, res.Content.Headers.ContentType!.ToString());
        Assert.DoesNotContain("gone", body);
        Assert.Contains("</body>", body);
    }

    [Fact]
    public async Task MapMinifiedCss_Single_ReturnsMinifiedCss()
    {
        Write("Styles/site.css", Samples.Css);
        var app = await Start(Build(a => a.MapMinifiedCss("/css/site.css", "Styles/site.css")));
        var (res, body) = await Get(app, "/css/site.css");
        Assert.Equal(CssType, res.Content.Headers.ContentType!.ToString());
        Assert.DoesNotContain("a comment", body);
        Assert.Contains("padding:0", body);
    }

    [Fact]
    public async Task MapMinifiedCss_Bundle_KeepsOrder()
    {
        Write("Styles/reset.css", ".reset { margin : 0 }");
        Write("Styles/site.css", ".site { margin : 1px }");
        var app = await Start(Build(a =>
            a.MapMinifiedCss("/css/bundle.css", ["Styles/reset.css", "Styles/site.css"])));
        var body = (await Get(app, "/css/bundle.css")).Body;
        Assert.True(body.IndexOf("reset", StringComparison.Ordinal) < body.IndexOf("site", StringComparison.Ordinal));
        Assert.Contains(".reset{margin:0}", body);
        Assert.Contains(".site{margin:1px}", body);
    }

    [Fact]
    public async Task MapMinifiedJs_SingleAndBundle()
    {
        Write("Scripts/a.js", "var   a = 1 ;");
        Write("Scripts/b.js", "var   b = 2 ;");
        var app = await Start(Build(x =>
        {
            x.MapMinifiedJs("/js/a.js", "Scripts/a.js");
            x.MapMinifiedJs("/js/app.js", ["Scripts/b.js", "Scripts/a.js"]);
        }));

        var (single, singleBody) = await Get(app, "/js/a.js");
        Assert.Equal(JsType, single.Content.Headers.ContentType!.ToString());
        Assert.Contains("var a=1", singleBody);

        var bundle = (await Get(app, "/js/app.js")).Body;
        Assert.True(bundle.IndexOf("b=2", StringComparison.Ordinal) < bundle.IndexOf("a=1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Production_MappedRoute_WinsOverWwwrootDuplicate()
    {
        Write("wwwroot/css/site.css", "/* WWWROOT COPY */\nbody { color : red }");
        Write("Styles/site.css", Samples.Css);
        var app = await Start(Build(a =>
        {
            a.UseStaticFiles();
            a.MapMinifiedCss("/css/site.css", "Styles/site.css");
        }));

        var (res, body) = await Get(app, "/css/site.css");
        Assert.Equal(CssType, res.Content.Headers.ContentType!.ToString());
        Assert.DoesNotContain("WWWROOT", body);
        Assert.DoesNotContain("a comment", body);
        Assert.Contains("padding:0", body);
    }

    [Fact]
    public async Task Development_ReturnsUnminifiedSource()
    {
        Write("wwwroot/css/site.css", "/* WWWROOT COPY */");
        Write("Styles/site.css", Samples.Css);
        var app = await Start(Build(a =>
        {
            a.UseStaticFiles();
            a.MapMinifiedCss("/css/site.css", "Styles/site.css");
        }, "Development"));

        var (res, body) = await Get(app, "/css/site.css");
        Assert.Equal(CssType, res.Content.Headers.ContentType!.ToString());
        Assert.Equal(Samples.Css, body);
    }

    [Fact]
    public async Task Development_WithMinifyInDevelopment_Minifies()
    {
        Write("Styles/site.css", Samples.Css);
        var app = await Start(Build(a => a.MapMinifiedCss("/css/site.css", "Styles/site.css"), "Development",
            o => o.MinifyInDevelopment = true));
        Assert.DoesNotContain("a comment", (await Get(app, "/css/site.css")).Body);
    }

    [Fact]
    public async Task FileOptions_MinifyFalse_ServesSourceUnchanged_AndOverridesApply()
    {
        Write("Styles/off.css", Samples.Css);
        Write("Scripts/a.js", "function  longName ( argument )  { return   argument ; }\nlongName(1);");
        var app = await Start(Build(a =>
        {
            a.MapMinifiedCss("/css/off.css", "Styles/off.css", o => o.Minify = false);
            a.MapMinifiedJs("/js/keep.js", "Scripts/a.js", o => o.ConfigureJavaScript = s =>
                s.LocalRenaming = NUglify.JavaScript.LocalRenaming.KeepAll);
        }));
        Assert.Equal(Samples.Css, (await Get(app, "/css/off.css")).Body);
        Assert.Contains("function longName(argument)", (await Get(app, "/js/keep.js")).Body);
    }

    [Fact]
    public async Task ExcludedMinFile_IsServedUnchanged()
    {
        const string source = "var   a  =  1 ;   // keep as-is\n";
        Write("Scripts/lib.min.js", source);
        var app = await Start(Build(a => a.MapMinifiedJs("/js/lib.min.js", "Scripts/lib.min.js")));
        Assert.Equal(source, (await Get(app, "/js/lib.min.js")).Body);
    }

    // ---- error conditions ----

    [Theory]
    [InlineData("Styles/site.scss")]
    [InlineData("Scripts/app.js")]
    public void MapMinifiedCss_WithNonCssSource_ThrowsBevel147(string source)
    {
        Write(source, "x");
        var ex = Assert.Throws<BevelMinifyException>(() => Build(a => a.MapMinifiedCss("/css/x.css", source)));
        Assert.Equal("BEVEL147", ex.Code);
        Assert.Contains(source, ex.Message);
    }

    [Fact]
    public void MapMinifiedJs_WithNonJsSource_ThrowsBevel147()
    {
        Write("Styles/site.css", "x");
        var ex = Assert.Throws<BevelMinifyException>(() => Build(a => a.MapMinifiedJs("/js/x.js", "Styles/site.css")));
        Assert.Equal("BEVEL147", ex.Code);
    }

    [Fact]
    public void MapMinifiedFile_WithUnknownExtension_ThrowsBevel147()
    {
        Write("Pages/notes.txt", "x");
        var ex = Assert.Throws<BevelMinifyException>(() => Build(a => a.MapMinifiedFile("/notes", "Pages/notes.txt")));
        Assert.Equal("BEVEL147", ex.Code);
    }

    [Fact]
    public void MapMinifiedCss_WithoutAddBevelMinify_ThrowsInvalidOperation_NamingAddBevelMinify()
    {
        Write("Styles/site.css", Samples.Css);
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Build(a => a.MapMinifiedCss("/css/site.css", "Styles/site.css"), addMinify: false));
        Assert.Contains("AddBevelMinify", ex.Message);
    }

    [Fact]
    public void MapMinified_RouteWithParameters_IsRejected()
    {
        Write("Styles/site.css", Samples.Css);
        Assert.Throws<ArgumentException>(() => Build(a => a.MapMinifiedCss("/css/{name}.css", "Styles/site.css")));
    }

    [Fact]
    public void MapMinified_MissingSource_FailsAtMapTime_NamingPath()
    {
        var ex = Assert.Throws<FileNotFoundException>(() =>
            Build(a => a.MapMinifiedCss("/css/site.css", "Styles/nope.css")));
        Assert.Contains("nope.css", ex.Message);
    }

    // ---- BEVEL146 ----

    [Fact]
    public void Bevel146_SourceInWwwrootAtSameRoute_WithNullOutputPath_Throws_ListingAllWorkarounds()
    {
        Write("wwwroot/css/site.css", Samples.Css);
        var ex = Assert.Throws<BevelMinifyException>(() =>
            Build(a => a.MapMinifiedCss("/css/site.css", "wwwroot/css/site.css"), distOutput: false));
        Assert.Equal("BEVEL146", ex.Code);
        Assert.Contains("move the source outside wwwroot", ex.Message);
        Assert.Contains("distinct route", ex.Message);
        Assert.Contains("OutputPath", ex.Message);
        Assert.Contains("/css/site.min.css", ex.Message);
        Assert.Contains("/diagnostics/bevel146", ex.Message);
    }

    [Fact]
    public void Bevel146_AlsoTriggersWhenOutputPathPointsAtWwwroot()
    {
        Write("wwwroot/css/site.css", Samples.Css);
        var ex = Assert.Throws<BevelMinifyException>(() => Build(
            a => a.MapMinifiedCss("/css/site.css", "wwwroot/css/site.css"),
            bevel: o => o.OutputPath = Path.Combine(Root, "wwwroot")));
        Assert.Equal("BEVEL146", ex.Code);
    }

    [Fact]
    public void Bevel146_NotRaised_WhenRouteDiffers_OrOutputIsSeparate_OrSourceOutsideWwwroot()
    {
        Write("wwwroot/css/site.css", Samples.Css);
        Write("Styles/site.css", Samples.Css);
        // distinct route
        Build(a => a.MapMinifiedCss("/css/site.min.css", "wwwroot/css/site.css"), distOutput: false);
        // separate output dir
        Build(a => a.MapMinifiedCss("/css/site.css", "wwwroot/css/site.css"));
        // source outside wwwroot
        Build(a => a.MapMinifiedCss("/css/site.css", "Styles/site.css"), distOutput: false);
    }

    [Fact]
    public async Task MappedSource_ReplacedWithSymlinkOutsideRoot_IsRejectedOnNextRequest()
    {
        Write("Src/a.css", Samples.Css);
        var outside = Path.Combine(Path.GetTempPath(), "bevel-outside-" + Guid.NewGuid().ToString("N") + ".css");
        File.WriteAllText(outside, ".secret { color : red }");
        try
        {
            var app = await Start(Build(a => a.MapMinifiedFile("/x/a.css", "Src/a.css")));
            Assert.Equal(System.Net.HttpStatusCode.OK, (await Get(app, "/x/a.css")).Response.StatusCode);
            File.Delete(Path_("Src/a.css"));
            try
            {
                File.CreateSymbolicLink(Path_("Src/a.css"), outside);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                return;
            }

            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => Get(app, "/x/a.css"));
            Assert.Contains("symbolic link", thrown.Message);
        }
        finally
        {
            File.Delete(outside);
        }
    }
}
