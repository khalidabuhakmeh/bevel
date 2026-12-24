using System.Text.Json;
using Bevel.Minify.Tests.TestSite;
using Microsoft.AspNetCore.Builder;

namespace Bevel.Minify.Tests;

public sealed class AssetFingerprintingTests : SiteTestBase
{
    [Fact]
    public async Task MinifiedRoutes_RenderAndFingerprintBeforePages_AndCascadeFontHash()
    {
        Write("wwwroot/fonts/inter.woff2", "font-v1");
        Write("Styles/site.css", "/* comment */\n@font-face { src: url('/fonts/inter.woff2'); }\nbody { color : red ; }\n");
        Write("Scripts/lib.js", Samples.Js);
        Write("Scripts/sw.js", "self.addEventListener('fetch', () => {});");
        Write("Pages/mapped.html", Samples.Html);

        void Map(WebApplication app)
        {
            app.MapMinifiedCss("/css/site.css", "Styles/site.css");
            app.MapMinifiedAssets("Scripts", "/scripts", "**/*.js");
            app.MapMinifiedFile("/mapped.html", "Pages/mapped.html");
            app.MapStatic("/", (ISiteLinks links) => BevelResults.Html(
                $"<link href=\"{links.Asset("/css/site.css")}\">" +
                $"<script src=\"{links.Asset("/scripts/lib.js")}\"></script>" +
                $"<script src=\"{links.Asset("/scripts/sw.js")}\"></script>"));
        }

        await Build(Map, bevel: o => o.Fingerprinting.Enabled = true).ExportStaticSiteAsync(cancellationToken: Ct);

        using var doc = JsonDocument.Parse(File.ReadAllText(Dist(".bevel-output.json")));
        var fp = doc.RootElement.GetProperty("fingerprints").EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.GetString()!);

        Assert.True(fp.ContainsKey("/fonts/inter.woff2"));
        Assert.True(fp.ContainsKey("/css/site.css"));
        Assert.True(fp.ContainsKey("/scripts/lib.js"));
        Assert.False(fp.ContainsKey("/mapped.html"));
        Assert.True(File.Exists(Dist("mapped.html")));

        var fontHashed = fp["/fonts/inter.woff2"];
        var cssHashed = fp["/css/site.css"];
        var jsHashed = fp["/scripts/lib.js"];

        var cssOut = File.ReadAllText(Dist(cssHashed.TrimStart('/')));
        Assert.DoesNotContain("comment", cssOut);
        Assert.Contains(fontHashed, cssOut);

        var html = File.ReadAllText(Dist("index.html"));
        Assert.Contains($"href=\"{cssHashed}\"", html);
        Assert.Contains($"src=\"{jsHashed}\"", html);

        // Editing the font cascades into the minified CSS hash on re-export.
        Write("wwwroot/fonts/inter.woff2", "font-v2");
        await Build(Map, bevel: o => o.Fingerprinting.Enabled = true).ExportStaticSiteAsync(cancellationToken: Ct);

        using var doc2 = JsonDocument.Parse(File.ReadAllText(Dist(".bevel-output.json")));
        var fp2 = doc2.RootElement.GetProperty("fingerprints").EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.GetString()!);
        Assert.NotEqual(fp["/fonts/inter.woff2"], fp2["/fonts/inter.woff2"]);
        Assert.NotEqual(fp["/css/site.css"], fp2["/css/site.css"]);
    }
}
