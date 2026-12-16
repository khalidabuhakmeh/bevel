using System.Text;
using System.Text.Json;
using Bevel.Minify.Tests.TestSite;
using Microsoft.AspNetCore.Builder;

namespace Bevel.Minify.Tests;

public sealed class ExportTests : SiteTestBase
{
    private const string Html = "<!DOCTYPE html>\n<html>\n<body>\n    <!-- dev comment -->\n    <p>\n        Hello      world\n    </p>\n</body>\n</html>\n";
    private const string MinJs = "!function(){var   a  = 1 ;  /* keep */ }();\n";

    private void Seed()
    {
        Write("Styles/site.css", Samples.Css);
        Write("Scripts/lib.js", Samples.Js);
        Write("Pages/mapped.html", Html);
        Write("wwwroot/css/a.css", Samples.Css);
        Write("wwwroot/js/b.js", Samples.Js);
        Write("wwwroot/js/b.min.js", MinJs);
        Write("wwwroot/legacy.html", Html);
        Write("wwwroot/readme.txt", "plain   text  stays\n");
    }

    private static void Map(WebApplication app)
    {
        app.MapStatic<MinPage>("/page");
        app.MapStatic("/html", () => BevelResults.Html(Html));
        app.MapMinifiedCss("/css/site.css", "Styles/site.css");
        app.MapMinifiedAssets("Scripts", "/scripts", "**/*.js");
        app.MapMinifiedFile("/mapped.html", "Pages/mapped.html");
    }

    private Dictionary<string, string> ReadManifest()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Dist(".bevel-output.json")));
        return doc.RootElement.GetProperty("files").EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.GetString()!);
    }

    private void AssertManifestMatchesDisk(string outputRoot)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(outputRoot, ".bevel-output.json")));
        var files = doc.RootElement.GetProperty("files").EnumerateObject().ToList();
        Assert.NotEmpty(files);
        foreach (var entry in files)
        {
            var full = Path.Combine(outputRoot, entry.Name.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(full), "manifest lists missing file " + entry.Name);
            Assert.Equal(entry.Value.GetString(), Sha(full));
        }
    }

    [Fact]
    public async Task Export_ToDist_MinifiesRenderedMappedAndCopiedFiles()
    {
        Seed();
        var app = Build(Map);
        await app.ExportStaticSiteAsync(cancellationToken: Ct);

        // rendered
        var page = File.ReadAllText(Dist("page/index.html"));
        Assert.DoesNotContain("a developer comment", page);
        Assert.Contains("</body>", page);
        var html = File.ReadAllText(Dist("html/index.html"));
        Assert.DoesNotContain("dev comment", html);
        Assert.Contains("Hello world", html);
        Assert.Contains("</body>", html);

        // mapped
        Assert.DoesNotContain("a comment", File.ReadAllText(Dist("css/site.css")));
        Assert.True(File.ReadAllText(Dist("scripts/lib.js")).Length < Samples.Js.Length);
        Assert.DoesNotContain("dev comment", File.ReadAllText(Dist("mapped.html")));

        // copied
        Assert.DoesNotContain("a comment", File.ReadAllText(Dist("css/a.css")));
        Assert.True(File.ReadAllText(Dist("js/b.js")).Length < Samples.Js.Length);
        Assert.DoesNotContain("dev comment", File.ReadAllText(Dist("legacy.html")));
        Assert.Contains("</body>", File.ReadAllText(Dist("legacy.html")));

        // excluded + non-minifiable are byte-identical
        Assert.Equal(File.ReadAllBytes(Path_("wwwroot/js/b.min.js")), File.ReadAllBytes(Dist("js/b.min.js")));
        Assert.Equal(File.ReadAllBytes(Path_("wwwroot/readme.txt")), File.ReadAllBytes(Dist("readme.txt")));

        // no BOM on minified output
        Assert.NotEqual(0xEF, File.ReadAllBytes(Dist("css/a.css"))[0]);
    }

    [Fact]
    public async Task Export_ManifestHashes_MatchEveryFileOnDisk()
    {
        Seed();
        var app = Build(Map);
        await app.ExportStaticSiteAsync(cancellationToken: Ct);

        var manifest = ReadManifest();
        foreach (var expected in new[]
                 {
                     "page/index.html", "html/index.html", "css/site.css", "scripts/lib.js", "mapped.html",
                     "css/a.css", "js/b.js", "js/b.min.js", "legacy.html", "readme.txt"
                 })
            Assert.Contains(expected, manifest.Keys);

        AssertManifestMatchesDisk(Path_("dist"));
        Assert.Equal(Sha(Path_("wwwroot/js/b.min.js")), manifest["js/b.min.js"]);
    }

    [Fact]
    public async Task ReExport_WithNoChanges_SucceedsCleanly_AndKeepsHashes()
    {
        Seed();
        var app = Build(Map);
        await app.ExportStaticSiteAsync(cancellationToken: Ct);
        var before = ReadManifest();

        await app.ExportStaticSiteAsync(cancellationToken: Ct);
        Assert.Equal(before, ReadManifest());
        AssertManifestMatchesDisk(Path_("dist"));

        // A fresh host (new process equivalent) over the same output also succeeds.
        var again = Build(Map);
        await again.ExportStaticSiteAsync(cancellationToken: Ct);
        Assert.Equal(before, ReadManifest());
        AssertManifestMatchesDisk(Path_("dist"));
    }

    [Fact]
    public async Task ReExport_AfterSourceEdit_UpdatesMinifiedOutput_AndManifest()
    {
        Seed();
        var app = Build(Map);
        await app.ExportStaticSiteAsync(cancellationToken: Ct);
        var before = ReadManifest();

        Write("wwwroot/css/a.css", ".edited { color : red }");
        File.SetLastWriteTimeUtc(Path_("wwwroot/css/a.css"), DateTime.UtcNow.AddMinutes(5));
        Write("Styles/site.css", ".mapped { color : blue }");
        File.SetLastWriteTimeUtc(Path_("Styles/site.css"), DateTime.UtcNow.AddMinutes(5));
        var again = Build(Map);
        await again.ExportStaticSiteAsync(cancellationToken: Ct);

        Assert.Equal(".edited{color:red}", File.ReadAllText(Dist("css/a.css")));
        Assert.Equal(".mapped{color:blue}", File.ReadAllText(Dist("css/site.css")));
        var after = ReadManifest();
        Assert.NotEqual(before["css/a.css"], after["css/a.css"]);
        Assert.NotEqual(before["css/site.css"], after["css/site.css"]);
        Assert.Equal(before["js/b.min.js"], after["js/b.min.js"]);
        AssertManifestMatchesDisk(Path_("dist"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public async Task Export_WithParallelism_IsDeterministic(int parallelism)
    {
        Seed();
        for (var i = 0; i < 20; i++) Write($"wwwroot/many/f{i}.css", $".c{i} {{ color : red ; }}");
        var app = Build(Map, bevel: o => o.ExportParallelism = parallelism);
        await app.ExportStaticSiteAsync(cancellationToken: Ct);
        for (var i = 0; i < 20; i++)
            Assert.Equal($".c{i}{{color:red}}", File.ReadAllText(Dist($"many/f{i}.css")));
        AssertManifestMatchesDisk(Path_("dist"));
    }

    [Fact]
    public async Task Export_WithMinifyAssetsOnExportFalse_CopiesVerbatim_ButStillMinifiesRendered()
    {
        Seed();
        var app = Build(Map, minify: o => o.MinifyAssetsOnExport = false);
        await app.ExportStaticSiteAsync(cancellationToken: Ct);
        Assert.Equal(Samples.Css, File.ReadAllText(Dist("css/a.css")));
        Assert.DoesNotContain("dev comment", File.ReadAllText(Dist("html/index.html")));
        AssertManifestMatchesDisk(Path_("dist"));
    }

    [Fact]
    public async Task Export_WithBrokenCss_UnderWarn_CopiesOriginal_AndManifestStillMatches()
    {
        Seed();
        const string broken = "a { color : red ; ";
        Write("wwwroot/css/broken.css", broken);
        var app = Build(Map, minify: o => o.OnError = BevelMinifyErrorPolicy.Warn);
        await app.ExportStaticSiteAsync(cancellationToken: Ct);
        Assert.False(string.IsNullOrWhiteSpace(File.ReadAllText(Dist("css/broken.css"))));
        AssertManifestMatchesDisk(Path_("dist"));
    }

    [Fact]
    public async Task Export_WithBrokenJs_UnderFail_FailsExport()
    {
        Seed();
        Write("wwwroot/js/broken.js", "function ( { var = ; ((");
        var app = Build(Map, minify: o => o.OnError = BevelMinifyErrorPolicy.Fail);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => app.ExportStaticSiteAsync(cancellationToken: Ct));
        Assert.Contains("BEVEL144", ex.ToString());
    }

    // ---- export into wwwroot ----

    [Fact]
    public async Task ExportIntoWwwroot_NonCollidingMappedSource_IsServedVerifiedWithoutRerendering()
    {
        Write("Styles/site.css", Samples.Css);
        Write("Pages/legacy.html", Html);
        Write("wwwroot/untouched.css", Samples.Css);
        void MapSite(WebApplication a)
        {
            a.MapMinifiedCss("/css/site.css", "Styles/site.css");
            a.MapMinifiedFile("/legacy-page.html", "Pages/legacy.html");
            a.MapStatic("/html", () => BevelResults.Html(Html));
        }

        var exporter = Build(MapSite, distOutput: false);
        await exporter.ExportStaticSiteAsync(cancellationToken: Ct);

        var exportedCss = File.ReadAllText(Path_("wwwroot/css/site.css"));
        Assert.DoesNotContain("a comment", exportedCss);
        Assert.True(File.Exists(Path_("wwwroot/.bevel-output.json")));
        AssertManifestMatchesDisk(Path_("wwwroot"));
        // hand-written wwwroot files are never changed in place
        Assert.Equal(Samples.Css, File.ReadAllText(Path_("wwwroot/untouched.css")));

        // The source changes AFTER export; a verified exported file must still be served, not a fresh render.
        Write("Styles/site.css", ".rerendered { color : lime }");
        File.SetLastWriteTimeUtc(Path_("Styles/site.css"), DateTime.UtcNow.AddMinutes(5));
        var server = await Start(Build(MapSite, distOutput: false));

        var (res, body) = await Get(server, "/css/site.css");
        Assert.Equal("text/css; charset=utf-8", res.Content.Headers.ContentType!.ToString());
        Assert.Equal(exportedCss, body);
        Assert.DoesNotContain("rerendered", body);

        var (_, legacy) = await Get(server, "/legacy-page.html");
        Assert.DoesNotContain("dev comment", legacy);
        Assert.Contains("</body>", legacy);
        var (_, rendered) = await Get(server, "/html");
        Assert.DoesNotContain("dev comment", rendered);
    }

    [Fact]
    public async Task ExportIntoWwwroot_DoesNotMinifyCopiedAssets()
    {
        Write("wwwroot/css/a.css", Samples.Css);
        var app = Build(a => a.MapStatic("/html", () => BevelResults.Html(Html)), distOutput: false);
        await app.ExportStaticSiteAsync(cancellationToken: Ct);
        Assert.Equal(Samples.Css, File.ReadAllText(Path_("wwwroot/css/a.css")));
        Assert.DoesNotContain("dev comment", File.ReadAllText(Path_("wwwroot/html/index.html")));
        AssertManifestMatchesDisk(Path_("wwwroot"));
    }

    [Fact]
    public async Task ExportIntoWwwroot_ReExportWithNoChanges_Succeeds()
    {
        Write("Styles/site.css", Samples.Css);
        void MapSite(WebApplication a) => a.MapMinifiedCss("/css/site.css", "Styles/site.css");
        await Build(MapSite, distOutput: false).ExportStaticSiteAsync(cancellationToken: Ct);
        await Build(MapSite, distOutput: false).ExportStaticSiteAsync(cancellationToken: Ct);
        AssertManifestMatchesDisk(Path_("wwwroot"));
        Assert.Equal(Encoding.UTF8.GetBytes(File.ReadAllText(Path_("wwwroot/css/site.css"))).Length,
            new FileInfo(Path_("wwwroot/css/site.css")).Length);
    }
}
