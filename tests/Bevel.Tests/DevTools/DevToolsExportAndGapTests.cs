using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests.DevTools;

/// <summary>R12 export exclusion plus remaining R4/R5/R9 gap tests from the security review matrix.</summary>
[Collection(ExitCodeCollection.Name)]
public sealed class DevToolsExportAndGapTests
{
    private static async Task<Dictionary<string, string>> ExportAsync(string environment, bool devTools)
    {
        var root = Path.Combine(Path.GetTempPath(), $"bevel-r12-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(root, "wwwroot"));
        File.WriteAllText(Path.Combine(root, "wwwroot", "site.css"), "x{}");
        var dist = Path.Combine(root, "out");
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
                { ContentRootPath = root, EnvironmentName = environment });
            builder.Services.AddBevel(o =>
            {
                o.ExportOnStart = true;
                o.ExportOutputPath = dist;
                o.DevTools.Enabled = devTools;
            });
            builder.Services.AddSingleton<TestArticleStore>();
            await using var app = builder.Build();
            app.MapStatic<TestHomePage>("/");
            app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
            await app.RunAsync().WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

            Assert.True(Directory.Exists(dist));
            return Directory.EnumerateFiles(dist, "*", SearchOption.AllDirectories).ToDictionary(
                f => Path.GetRelativePath(dist, f).Replace('\\', '/'),
                f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))) + ":" + new FileInfo(f).Length);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task R12_export_is_byte_identical_with_dev_tools_on_off_in_any_environment()
    {
        var baseline = await ExportAsync("Production", false);
        Assert.NotEmpty(baseline);
        Assert.Contains("index.html", baseline.Keys);
        foreach (var (env, on) in new[] { ("Production", true), ("Development", true), ("Development", false) })
        {
            var other = await ExportAsync(env, on);
            Assert.Equal(baseline.OrderBy(k => k.Key), other.OrderBy(k => k.Key));
            Assert.DoesNotContain(other.Keys, k => k.Contains("_bevel", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public async Task R12_export_contains_no_devtools_markers()
    {
        var root = Path.Combine(Path.GetTempPath(), $"bevel-r12m-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        var dist = Path.Combine(root, "out");
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
                { ContentRootPath = root, EnvironmentName = "Development" });
            builder.Services.AddBevel(o => { o.ExportOnStart = true; o.ExportOutputPath = dist; });
            await using var app = builder.Build();
            app.MapStatic<TestHomePage>("/");
            await app.RunAsync().WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
            foreach (var f in Directory.EnumerateFiles(dist, "*", SearchOption.AllDirectories))
            {
                Assert.DoesNotContain("_bevel", f);
                var text = File.ReadAllText(f);
                Assert.DoesNotContain("data-bevel-devtools", text);
                Assert.DoesNotContain("bevel-devtools", text);
            }
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private static void Pages(WebApplication app) => app.Use(async (c, next) =>
    {
        switch (c.Request.Path.Value)
        {
            case "/t/sse":
                c.Response.ContentType = "text/event-stream";
                await c.Response.WriteAsync("data: <body></body>\n\n");
                break;
            case "/t/206":
                c.Response.StatusCode = 206;
                c.Response.ContentType = "text/html";
                await c.Response.WriteAsync("<body>p</body>");
                break;
            case "/t/304":
                c.Response.StatusCode = 304;
                c.Response.ContentType = "text/html";
                break;
            case "/t/br":
                c.Response.Headers.ContentEncoding = "br";
                c.Response.ContentType = "text/html";
                await c.Response.WriteAsync("<body>b</body>");
                break;
            case "/t/utf16":
                c.Response.ContentType = "text/html; charset=utf-16";
                await c.Response.Body.WriteAsync(Encoding.Unicode.GetBytes("<body>u</body>"));
                break;
            default: await next(c); break;
        }
    });

    [Theory]
    [InlineData("/t/sse")]
    [InlineData("/t/206")]
    [InlineData("/t/304")]
    [InlineData("/t/br")]
    public async Task R9_skipped_responses_are_untouched(string path)
    {
        await using var host = await DevToolsTestHost.StartAsync(pipeline: Pages);
        var r = await host.SendAsync(path, devToolsHeader: false);
        Assert.DoesNotContain("data-bevel-devtools", r.Body);
    }

    [Fact]
    public async Task R9_utf16_response_is_not_corrupted()
    {
        await using var host = await DevToolsTestHost.StartAsync(pipeline: Pages);
        var ctx = await host.SendRawAsync("/t/utf16");
        Assert.Equal(Encoding.Unicode.GetBytes("<body>u</body>"), ctx);
    }

    [Theory]
    [InlineData("/_bevel/api/v1/site")]
    [InlineData("/_bevel")]
    [InlineData("/_bevel/assets/toolbar.js")]
    [InlineData("/_bevel/api/v1/nope")]
    [InlineData("/_bevel/nope")]
    public async Task R5_R4_headers_and_no_cors_on_every_gated_in_response(string path)
    {
        await using var host = await DevToolsTestHost.StartAsync();
        foreach (var method in new[] { "GET", "OPTIONS", "POST" })
        {
            var r = await host.SendAsync(path, method);
            Assert.True(r.Headers["Cache-Control"].Count > 0);
            Assert.Equal("nosniff", r.Headers["X-Content-Type-Options"]);
            Assert.Equal("no-referrer", r.Headers["Referrer-Policy"]);
            Assert.Equal("DENY", r.Headers["X-Frame-Options"]);
            Assert.DoesNotContain(r.Headers.Keys, k => k.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase));
            if (method != "GET") Assert.NotEqual(200, r.Status);
        }
    }

    [Fact]
    public async Task R5_gate_rejected_responses_are_bare_404_without_cors()
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var r = await host.SendAsync("/_bevel/api/v1/site", ip: "203.0.113.9", method: "OPTIONS");
        Assert.Equal(404, r.Status);
        Assert.DoesNotContain(r.Headers.Keys, k => k.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase));
        r = await host.SendAsync("/_bevel/api/v1/site", host: "attacker.example");
        Assert.Equal(404, r.Status);
        Assert.DoesNotContain("sites", r.Body);
    }
}
