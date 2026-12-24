using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bevel.Tests;

public sealed class AssetFingerprintingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-fp-{Guid.NewGuid():N}");

    public AssetFingerprintingTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }
        catch (IOException)
        {
        }
    }

    private string Write(string rel, string content)
    {
        var full = Path.Combine(_root, rel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content, new UTF8Encoding(false));
        return full;
    }

    private string Dist => Path.Combine(_root, "dist");
    private string WebRoot => Path.Combine(_root, "wwwroot");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Sha(string path) =>
        Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    private static string ShaText(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static Dictionary<string, string>? ReadFingerprints(string root)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, ".bevel-output.json")));
        if (!doc.RootElement.TryGetProperty("fingerprints", out var fp)) return null;
        return fp.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
    }

    private static Dictionary<string, string> ReadFiles(string root)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, ".bevel-output.json")));
        return doc.RootElement.GetProperty("files").EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.GetString()!);
    }

    private WebApplication Build(
        Action<BevelOptions>? configure = null,
        Action<IServiceCollection>? services = null,
        Action<WebApplication>? map = null,
        Action<WebApplication>? middleware = null,
        string environment = "Production",
        bool distOutput = true)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = _root,
            WebRootPath = WebRoot,
            EnvironmentName = environment
        });
        builder.WebHost.UseTestServer();
        services?.Invoke(builder.Services);
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            if (distOutput) o.OutputPath = Dist;
            configure?.Invoke(o);
        });
        var app = builder.Build();
        middleware?.Invoke(app);
        map?.Invoke(app);
        return app;
    }

    [Fact]
    public async Task Default_IsDisabled_AndOmitsFingerprintsFromManifest()
    {
        Write("wwwroot/css/site.css", "body{color:red}");
        Write("wwwroot/js/app.js", "console.log(1);");

        await using var app = Build(map: a =>
            a.MapStatic("/", (ISiteLinks links) =>
                BevelResults.Html($"<link href=\"{links.Asset("/css/site.css")}\">")));
        await app.ExportStaticSiteAsync(cancellationToken: Ct);

        Assert.True(File.Exists(Path.Combine(Dist, "css/site.css")));
        Assert.True(File.Exists(Path.Combine(Dist, "js/app.js")));
        Assert.Null(ReadFingerprints(Dist));
        Assert.Contains("href=\"/css/site.css\"", File.ReadAllText(Path.Combine(Dist, "index.html")));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(33)]
    public async Task Validation_RejectsOutOfRangeHashLength(int length)
    {
        await Assert.ThrowsAsync<OptionsValidationException>(async () =>
        {
            await using var app = Build(o =>
            {
                o.Fingerprinting.Enabled = true;
                o.Fingerprinting.HashLength = length;
            });
            await app.StartAsync(Ct);
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData("/css/**")]
    [InlineData("../a.css")]
    public async Task Validation_RejectsInvalidIncludeAndExcludeGlobs(string glob)
    {
        await Assert.ThrowsAsync<OptionsValidationException>(async () =>
        {
            await using var appInclude = Build(o =>
            {
                o.Fingerprinting.Enabled = true;
                o.Fingerprinting.Include.Add(glob);
            });
            await appInclude.StartAsync(Ct);
        });

        await Assert.ThrowsAsync<OptionsValidationException>(async () =>
        {
            await using var appExclude = Build(o =>
            {
                o.Fingerprinting.Enabled = true;
                o.Fingerprinting.Exclude.Add(glob);
            });
            await appExclude.StartAsync(Ct);
        });
    }

    [Fact]
    public async Task DistExport_FingerprintsIncludedTypes_RespectsDefaults_AndWritesManifest()
    {
        var css = "body{color:black}";
        var js = "console.log('hi');";
        var font = "woff2-bytes";
        Write("wwwroot/css/site.css", css);
        Write("wwwroot/js/app.js", js);
        Write("wwwroot/fonts/inter.woff2", font);
        Write("wwwroot/sw.js", "self.addEventListener('fetch',()=>{});");
        Write("wwwroot/service-worker.js", "self.skipWaiting();");
        Write("wwwroot/pagefind/pagefind.js", "export const ok=1;");
        Write("wwwroot/.well-known/assetlinks.js", "[]");
        Write("wwwroot/img/logo.png", "png-bytes");
        Write("wwwroot/readme.txt", "hello");

        await using var app = Build(
            o => o.Fingerprinting.Enabled = true,
            map: a => a.MapStatic("/", (ISiteLinks links) => BevelResults.Html(
                $"<link href=\"{links.Asset("/css/site.css")}\">" +
                $"<script src=\"{links.Asset("/js/app.js")}\"></script>" +
                $"<link href=\"{links.Asset("/fonts/inter.woff2")}\">" +
                $"<img src=\"{links.Asset("/img/logo.png")}\">")));
        await app.ExportStaticSiteAsync(cancellationToken: Ct);

        var fp = ReadFingerprints(Dist);
        Assert.NotNull(fp);
        var cssHash = ShaText(css)[..8];
        var jsHash = ShaText(js)[..8];
        var fontHash = ShaText(font)[..8];
        Assert.Equal($"/css/site.{cssHash}.css", fp["/css/site.css"]);
        Assert.Equal($"/js/app.{jsHash}.js", fp["/js/app.js"]);
        Assert.Equal($"/fonts/inter.{fontHash}.woff2", fp["/fonts/inter.woff2"]);
        Assert.Equal(3, fp.Count);

        Assert.False(File.Exists(Path.Combine(Dist, "css/site.css")));
        Assert.True(File.Exists(Path.Combine(Dist, $"css/site.{cssHash}.css")));
        Assert.True(File.Exists(Path.Combine(Dist, $"js/app.{jsHash}.js")));
        Assert.True(File.Exists(Path.Combine(Dist, $"fonts/inter.{fontHash}.woff2")));

        // Excluded and non-included files stay unhashed.
        Assert.True(File.Exists(Path.Combine(Dist, "sw.js")));
        Assert.True(File.Exists(Path.Combine(Dist, "service-worker.js")));
        Assert.True(File.Exists(Path.Combine(Dist, "pagefind/pagefind.js")));
        Assert.True(File.Exists(Path.Combine(Dist, ".well-known/assetlinks.js")));
        Assert.True(File.Exists(Path.Combine(Dist, "img/logo.png")));
        Assert.True(File.Exists(Path.Combine(Dist, "readme.txt")));

        var html = File.ReadAllText(Path.Combine(Dist, "index.html"));
        Assert.Contains($"href=\"/css/site.{cssHash}.css\"", html);
        Assert.Contains($"src=\"/js/app.{jsHash}.js\"", html);
        Assert.Contains($"href=\"/fonts/inter.{fontHash}.woff2\"", html);
        Assert.Contains("src=\"/img/logo.png\"", html);

        var files = ReadFiles(Dist);
        Assert.Equal(Sha(Path.Combine(Dist, $"css/site.{cssHash}.css")), files[$"css/site.{cssHash}.css"]);
        Assert.Equal(Sha(Path.Combine(Dist, $"js/app.{jsHash}.js")), files[$"js/app.{jsHash}.js"]);
        Assert.Equal(Sha(Path.Combine(Dist, $"fonts/inter.{fontHash}.woff2")), files[$"fonts/inter.{fontHash}.woff2"]);
    }

    [Fact]
    public async Task KeepUnfingerprinted_WritesBothCopies_IncludingTransformedAndRewrittenCss()
    {
        Write("wwwroot/fonts/inter.woff2", "font-v1");
        Write("wwwroot/css/site.css", "@font-face{src:url('/fonts/inter.woff2');}");

        await using var app = Build(
            o =>
            {
                o.Fingerprinting.Enabled = true;
                o.Fingerprinting.KeepUnfingerprinted = true;
            },
            services: s => s.AddSingleton<IBevelAssetTransform>(new FakeAssetTransform("/*t*/")),
            map: a => a.MapStatic("/", (ISiteLinks links) =>
                BevelResults.Html(links.Asset("/css/site.css"))));
        await app.ExportStaticSiteAsync(cancellationToken: Ct);

        var fp = ReadFingerprints(Dist)!;
        var cssHashed = fp["/css/site.css"].TrimStart('/');
        var fontHashed = fp["/fonts/inter.woff2"].TrimStart('/');
        Assert.True(File.Exists(Path.Combine(Dist, "css/site.css")));
        Assert.True(File.Exists(Path.Combine(Dist, cssHashed)));
        Assert.True(File.Exists(Path.Combine(Dist, "fonts/inter.woff2")));
        Assert.True(File.Exists(Path.Combine(Dist, fontHashed)));

        var files = ReadFiles(Dist);
        Assert.Contains("css/site.css", files.Keys);
        Assert.Contains(cssHashed, files.Keys);
        Assert.Contains("fonts/inter.woff2", files.Keys);
        Assert.Contains(fontHashed, files.Keys);
        Assert.Equal(File.ReadAllText(Path.Combine(Dist, "css/site.css")),
            File.ReadAllText(Path.Combine(Dist, cssHashed)));
        Assert.StartsWith("/*t*/", File.ReadAllText(Path.Combine(Dist, cssHashed)));
    }

    [Fact]
    public async Task InPlaceWwwroot_DoubleExport_DoesNotDoubleHash_AndCleansStaleHashes()
    {
        var sourcePath = Write("wwwroot/css/site.css", "body{color:red}");
        void Map(WebApplication a) => a.MapStatic("/", (ISiteLinks links) =>
            BevelResults.Html($"<link href=\"{links.Asset("/css/site.css")}\">"));

        await using (var first = Build(o => o.Fingerprinting.Enabled = true, map: Map, distOutput: false))
            await first.ExportStaticSiteAsync(cancellationToken: Ct);

        var fp1 = ReadFingerprints(WebRoot)!;
        var hashed1 = fp1["/css/site.css"].TrimStart('/');
        Assert.True(File.Exists(Path.Combine(WebRoot, hashed1)));
        Assert.Equal("body{color:red}", File.ReadAllText(sourcePath));
        Assert.DoesNotContain("css/site.css", ReadFiles(WebRoot).Keys);
        var manifest1 = File.ReadAllText(Path.Combine(WebRoot, ".bevel-output.json"));

        // Second export (fresh host) with no edits must not double-hash.
        await using (var second = Build(o => o.Fingerprinting.Enabled = true, map: Map, distOutput: false))
            await second.ExportStaticSiteAsync(cancellationToken: Ct);

        var manifest2 = File.ReadAllText(Path.Combine(WebRoot, ".bevel-output.json"));
        Assert.Equal(manifest1, manifest2);
        Assert.Single(Directory.GetFiles(Path.Combine(WebRoot, "css"), "site.*.css"));

        // Edit source -> new hash written, stale hash deleted, source untouched.
        Write("wwwroot/css/site.css", "body{color:blue}");
        await using (var third = Build(o => o.Fingerprinting.Enabled = true, map: Map, distOutput: false))
            await third.ExportStaticSiteAsync(cancellationToken: Ct);

        var fp3 = ReadFingerprints(WebRoot)!;
        var hashed3 = fp3["/css/site.css"].TrimStart('/');
        Assert.NotEqual(hashed1, hashed3);
        Assert.False(File.Exists(Path.Combine(WebRoot, hashed1)));
        Assert.True(File.Exists(Path.Combine(WebRoot, hashed3)));
        Assert.Equal("body{color:blue}", File.ReadAllText(sourcePath));
        Assert.Single(Directory.GetFiles(Path.Combine(WebRoot, "css"), "site.*.css"));
    }

    [Fact]
    public async Task Development_ReturnsUnhashedUrls_AndSetsNoImmutableHeader()
    {
        Write("wwwroot/css/site.css", "body{color:red}");
        void Map(WebApplication a)
        {
            a.MapStatic("/asset-url", (ISiteLinks links) => BevelResults.Text(links.Asset("/css/site.css")))
                .ExcludeFromStaticExport();
        }

        await using (var exporter = Build(o => o.Fingerprinting.Enabled = true, map: Map, distOutput: false))
            await exporter.ExportStaticSiteAsync(cancellationToken: Ct);

        var hashedUrl = ReadFingerprints(WebRoot)!["/css/site.css"];

        await using var devApp = Build(
            o => o.Fingerprinting.Enabled = true,
            map: Map,
            middleware: a =>
            {
                a.UseBevelAssetCaching();
                a.UseStaticFiles();
            },
            environment: Environments.Development,
            distOutput: false);
        await devApp.StartAsync(Ct);
        var client = devApp.GetTestClient();

        Assert.Equal("/css/site.css", await client.GetStringAsync("/asset-url", Ct));
        var cssRes = await client.GetAsync(hashedUrl, Ct);
        Assert.True(cssRes.IsSuccessStatusCode);
        Assert.DoesNotContain("immutable", cssRes.Headers.CacheControl?.ToString() ?? "");
    }

    [Fact]
    public async Task Production_LiveServing_ResolvesFingerprints_AndUseBevelAssetCachingSetsImmutable()
    {
        Write("wwwroot/css/site.css", "body{color:green}");
        Write("wwwroot/sw.js", "/* sw */");

        void Map(WebApplication a)
        {
            a.MapStatic("/live", (ISiteLinks links) => BevelResults.Text(links.Asset("/css/site.css")))
                .ExcludeFromStaticExport();
            a.MapStatic("/custom-cache.css", () => BevelResults.Text("body{color:purple}", "text/css; charset=utf-8"))
                .FingerprintAsset();
            a.MapStatic("/", () => BevelResults.Html("<h1>Home</h1>"));
        }

        await using (var exporter = Build(o => o.Fingerprinting.Enabled = true, map: Map, distOutput: false))
            await exporter.ExportStaticSiteAsync(cancellationToken: Ct);

        var fp = ReadFingerprints(WebRoot)!;
        var hashedCss = fp["/css/site.css"];
        var hashedCustom = fp["/custom-cache.css"];

        await using var prodApp = Build(
            o => o.Fingerprinting.Enabled = true,
            map: Map,
            middleware: a =>
            {
                a.UseBevelAssetCaching();
                a.Use(async (ctx, next) =>
                {
                    if (string.Equals(ctx.Request.Path.Value, hashedCustom, StringComparison.OrdinalIgnoreCase))
                        ctx.Response.Headers.CacheControl = "private, max-age=60";
                    await next();
                });
                a.UseStaticFiles();
            },
            environment: Environments.Production,
            distOutput: false);
        await prodApp.StartAsync(Ct);
        var client = prodApp.GetTestClient();

        // Hybrid live route resolves fingerprinted asset URL from manifest.
        Assert.Equal(hashedCss, await client.GetStringAsync("/live", Ct));

        // Fingerprinted static file receives immutable header.
        var cssRes = await client.GetAsync(hashedCss, Ct);
        Assert.True(cssRes.IsSuccessStatusCode);
        Assert.Equal("public, max-age=31536000, immutable", cssRes.Headers.CacheControl?.ToString());

        // HTML page and unfingerprinted sw.js do NOT get immutable.
        var htmlRes = await client.GetAsync("/", Ct);
        Assert.DoesNotContain("immutable", htmlRes.Headers.CacheControl?.ToString() ?? "");
        var swRes = await client.GetAsync("/sw.js", Ct);
        Assert.DoesNotContain("immutable", swRes.Headers.CacheControl?.ToString() ?? "");

        // Existing Cache-Control header is preserved.
        var customRes = await client.GetAsync(hashedCustom, Ct);
        Assert.Equal("max-age=60, private", customRes.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task AssetTransform_HashMatchesTransformedBytes()
    {
        Write("wwwroot/css/site.css", "body{color:red}");

        await using var app = Build(
            o => o.Fingerprinting.Enabled = true,
            services: s => s.AddSingleton<IBevelAssetTransform>(new FakeAssetTransform("/*min*/")));
        await app.ExportStaticSiteAsync(cancellationToken: Ct);

        var expectedHash = ShaText("/*min*/body{color:red}")[..8];
        var fp = ReadFingerprints(Dist)!;
        Assert.Equal($"/css/site.{expectedHash}.css", fp["/css/site.css"]);
        Assert.Equal("/*min*/body{color:red}", File.ReadAllText(Path.Combine(Dist, $"css/site.{expectedHash}.css")));
    }

    [Fact]
    public async Task CssUrlRewriting_HandlesAllForms_AndCascadesHashChanges()
    {
        var css = """
                  /* url(/fonts/a.woff2) */
                  .note::before { content: "url(/fonts/a.woff2)"; }
                  @font-face {
                    src: url("/fonts/a.woff2"),
                         url('../fonts/b.woff2?v=8'),
                         url(/fonts/a.woff2#id),
                         url(data:font/woff2;base64,AAA),
                         url(https://cdn.example/c.woff2),
                         url(#svg-id);
                  }
                  .x { background: my-url(/fonts/a.woff2); }
                  """;
        Write("wwwroot/fonts/a.woff2", "font-a-v1");
        Write("wwwroot/fonts/b.woff2", "font-b-v1");
        Write("wwwroot/css/site.css", css);

        await using (var app1 = Build(o => o.Fingerprinting.Enabled = true))
            await app1.ExportStaticSiteAsync(cancellationToken: Ct);

        var fp1 = ReadFingerprints(Dist)!;
        var aHash1 = ShaText("font-a-v1")[..8];
        var bHash1 = ShaText("font-b-v1")[..8];
        var cssOut1 = File.ReadAllText(Path.Combine(Dist, fp1["/css/site.css"].TrimStart('/')));

        Assert.Contains("/* url(/fonts/a.woff2) */", cssOut1);
        Assert.Contains("content: \"url(/fonts/a.woff2)\";", cssOut1);
        Assert.Contains($"url(\"/fonts/a.{aHash1}.woff2\")", cssOut1);
        Assert.Contains($"url('../fonts/b.{bHash1}.woff2?v=8')", cssOut1);
        Assert.Contains($"url(/fonts/a.{aHash1}.woff2#id)", cssOut1);
        Assert.Contains("url(data:font/woff2;base64,AAA)", cssOut1);
        Assert.Contains("url(https://cdn.example/c.woff2)", cssOut1);
        Assert.Contains("url(#svg-id)", cssOut1);
        Assert.Contains("my-url(/fonts/a.woff2)", cssOut1);

        // Changing font a changes BOTH font a's hash AND the stylesheet hash.
        Write("wwwroot/fonts/a.woff2", "font-a-v2");
        await using (var app2 = Build(o => o.Fingerprinting.Enabled = true))
            await app2.ExportStaticSiteAsync(cancellationToken: Ct);

        var fp2 = ReadFingerprints(Dist)!;
        Assert.NotEqual(fp1["/fonts/a.woff2"], fp2["/fonts/a.woff2"]);
        Assert.NotEqual(fp1["/css/site.css"], fp2["/css/site.css"]);

        // With RewriteCssUrls = false, CSS stays untouched and independent of font changes.
        Write("wwwroot/fonts/a.woff2", "font-a-v3");
        await using (var app3 = Build(o =>
                     {
                         o.Fingerprinting.Enabled = true;
                         o.Fingerprinting.RewriteCssUrls = false;
                     }))
            await app3.ExportStaticSiteAsync(cancellationToken: Ct);

        var fp3 = ReadFingerprints(Dist)!;
        var cssOut3 = File.ReadAllText(Path.Combine(Dist, fp3["/css/site.css"].TrimStart('/')));
        Assert.Equal(css, cssOut3);
        Assert.Equal($"/css/site.{ShaText(css)[..8]}.css", fp3["/css/site.css"]);
    }

    [Fact]
    public async Task Links_Asset_Route_PathBase_And_FingerprintAsset_WorkTogether()
    {
        Write("wwwroot/fonts/icon.woff2", "icon-bytes");
        var expectedFontHash = ShaText("icon-bytes")[..8];
        var expectedRouteHash = ShaText("/*custom*/")[..8];

        await using var app = Build(
            o =>
            {
                o.Fingerprinting.Enabled = true;
                o.PathBase = "/repo";
            },
            map: a =>
            {
                a.MapStatic("/gen/custom.css", () => BevelResults.Text("/*custom*/", "text/css; charset=utf-8"))
                    .FingerprintAsset();
                a.MapStatic("/", (ISiteLinks links) => BevelResults.Html(string.Join('|',
                    links.Asset("/fonts/icon.woff2?v=8#a"),
                    links.Asset("/posts/hello/"),
                    links.Asset("https://example.com/a.css"),
                    links.Asset("//cdn.example.com/b.css"),
                    links.Asset("/gen/custom.css"),
                    links.Route("/gen/custom.css"))));
            });
        await app.ExportStaticSiteAsync(cancellationToken: Ct);

        var fp = ReadFingerprints(Dist)!;
        // Manifest keys/values stay unprefixed.
        Assert.Equal($"/fonts/icon.{expectedFontHash}.woff2", fp["/fonts/icon.woff2"]);
        Assert.Equal($"/gen/custom.{expectedRouteHash}.css", fp["/gen/custom.css"]);

        var html = File.ReadAllText(Path.Combine(Dist, "index.html"));
        var parts = html.Split('|');
        Assert.Equal($"/repo/fonts/icon.{expectedFontHash}.woff2?v=8#a", parts[0]);
        Assert.Equal("/repo/posts/hello/", parts[1]);
        Assert.Equal("https://example.com/a.css", parts[2]);
        Assert.Equal("//cdn.example.com/b.css", parts[3]);
        Assert.Equal($"/repo/gen/custom.{expectedRouteHash}.css", parts[4]);
        Assert.Equal($"/repo/gen/custom.{expectedRouteHash}.css", parts[5]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/repo")]
    public async Task RewriteHtmlLinks_FingerprintsAssetLinks_WithOrWithoutPathBase(string pathBase)
    {
        Write("wwwroot/css/site.css", "body{}");
        Write("wwwroot/js/app.js", "var x=1;");
        var cssHash = ShaText("body{}")[..8];
        var jsHash = ShaText("var x=1;")[..8];
        var raw = "<link rel=\"stylesheet\" href=\"/css/site.css\"><script src=\"/js/app.js?v=1\"></script><a href=\"/about\">About</a>";

        await using var app = Build(
            o =>
            {
                o.Fingerprinting.Enabled = true;
                o.RewriteHtmlLinks = true;
                o.PathBase = pathBase;
            },
            map: a =>
            {
                a.MapStatic("/", () => BevelResults.Html(raw));
                a.MapStatic("/manual", (ISiteLinks links) => BevelResults.Html(links.RewriteHtmlLinks(raw)));
            });
        await app.ExportStaticSiteAsync(cancellationToken: Ct);

        var expected =
            $"<link rel=\"stylesheet\" href=\"{pathBase}/css/site.{cssHash}.css\">" +
            $"<script src=\"{pathBase}/js/app.{jsHash}.js?v=1\"></script>" +
            $"<a href=\"{pathBase}/about\">About</a>";
        Assert.Equal(expected, File.ReadAllText(Path.Combine(Dist, "index.html")));
        Assert.Equal(expected, File.ReadAllText(Path.Combine(Dist, "manual/index.html")));
    }

    [Fact]
    public async Task ParallelExports_AreByteIdentical()
    {
        Write("wwwroot/fonts/inter.woff2", "font-data");
        Write("wwwroot/css/site.css", "@font-face{src:url('/fonts/inter.woff2');}");
        for (var i = 0; i < 8; i++)
            Write($"wwwroot/js/m{i}.js", $"export const v={i};");

        void Map(WebApplication a)
        {
            for (var i = 0; i < 8; i++)
            {
                var idx = i;
                a.MapStatic($"/p{idx}", (ISiteLinks links) =>
                    BevelResults.Html($"<link href=\"{links.Asset("/css/site.css")}\"><script src=\"{links.Asset($"/js/m{idx}.js")}\"></script>"));
            }
        }

        string manifest1, manifest4, css1, css4;
        string[] pages1, pages4;

        await using (var a1 = Build(o =>
                     {
                         o.Fingerprinting.Enabled = true;
                         o.ExportParallelism = 1;
                     }, map: Map))
            await a1.ExportStaticSiteAsync(cancellationToken: Ct);

        manifest1 = File.ReadAllText(Path.Combine(Dist, ".bevel-output.json"));
        var fp1 = ReadFingerprints(Dist)!;
        css1 = File.ReadAllText(Path.Combine(Dist, fp1["/css/site.css"].TrimStart('/')));
        pages1 = Enumerable.Range(0, 8).Select(i => File.ReadAllText(Path.Combine(Dist, $"p{i}/index.html"))).ToArray();

        Directory.Delete(Dist, true);

        await using (var a4 = Build(o =>
                     {
                         o.Fingerprinting.Enabled = true;
                         o.ExportParallelism = 4;
                     }, map: Map))
            await a4.ExportStaticSiteAsync(cancellationToken: Ct);

        manifest4 = File.ReadAllText(Path.Combine(Dist, ".bevel-output.json"));
        var fp4 = ReadFingerprints(Dist)!;
        css4 = File.ReadAllText(Path.Combine(Dist, fp4["/css/site.css"].TrimStart('/')));
        pages4 = Enumerable.Range(0, 8).Select(i => File.ReadAllText(Path.Combine(Dist, $"p{i}/index.html"))).ToArray();

        Assert.Equal(manifest1, manifest4);
        Assert.Equal(css1, css4);
        Assert.Equal(pages1, pages4);
    }
}
