using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Bevel.Tests.DevTools;

public sealed class DevNoCacheMiddlewareTests
{
    [Fact]
    public async Task Development_sets_no_store_on_html_static_and_asset_folder_responses()
    {
        var root = Path.Combine(Path.GetTempPath(), $"bevel-nocache-{Guid.NewGuid():N}");
        var webRoot = Path.Combine(root, "wwwroot");
        var assets = Path.Combine(root, "ContentAssets");
        Directory.CreateDirectory(webRoot);
        Directory.CreateDirectory(assets);
        await File.WriteAllTextAsync(Path.Combine(webRoot, "site.css"), "body { color: black; }",
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(assets, "diagram.svg"), "<svg></svg>",
            TestContext.Current.CancellationToken);

        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = root,
                WebRootPath = webRoot,
                EnvironmentName = "Development"
            });
            builder.WebHost.UseTestServer();
            builder.Logging.ClearProviders();
            builder.Services.AddBevel(o =>
            {
                o.ExportOnStart = false;
                o.AssetFolders.Add(new BevelAssetFolder("ContentAssets", "/media", "*.svg"));
            });
            await using var app = builder.Build();
            app.UseStaticFiles();
            app.MapStatic<Components.TestHomePage>("/");
            await app.StartAsync(TestContext.Current.CancellationToken);

            foreach (var (method, path) in new[]
                     {
                         ("GET", "/"),
                         ("HEAD", "/"),
                         ("GET", "/site.css"),
                         ("GET", "/media/diagram.svg")
                     })
            {
                var ctx = await app.GetTestServer().SendAsync(c =>
                {
                    c.Request.Method = method;
                    c.Request.Path = path;
                    c.Request.Host = new HostString("localhost");
                    c.Connection.RemoteIpAddress = IPAddress.Loopback;
                }, TestContext.Current.CancellationToken);

                Assert.Equal(200, ctx.Response.StatusCode);
                Assert.Equal("no-store", ctx.Response.Headers.CacheControl.ToString());
            }
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Preserves_explicit_cache_control_header()
    {
        await using var host = await DevToolsTestHost.StartAsync(pipeline: app =>
        {
            app.MapGet("/explicit-no-cache", (HttpContext http) =>
            {
                http.Response.Headers.CacheControl = "no-cache";
                return Results.Text("ok");
            });
            app.MapGet("/explicit-max-age", (HttpContext http) =>
            {
                http.Response.Headers.CacheControl = "public, max-age=60";
                return Results.Text("ok");
            });
        });

        var r1 = await host.SendAsync("/explicit-no-cache", devToolsHeader: false);
        Assert.Equal(200, r1.Status);
        Assert.Equal("no-cache", r1.Headers.CacheControl.ToString());

        var r2 = await host.SendAsync("/explicit-max-age", devToolsHeader: false);
        Assert.Equal(200, r2.Status);
        Assert.Equal("public, max-age=60", r2.Headers.CacheControl.ToString());
    }

    [Fact]
    public async Task Does_not_set_no_store_on_404_or_post()
    {
        await using var host = await DevToolsTestHost.StartAsync(pipeline: app =>
        {
            app.MapPost("/submit", () => Results.Ok(new { saved = true }));
        });

        var notFound = await host.SendAsync("/does-not-exist", devToolsHeader: false);
        Assert.Equal(404, notFound.Status);
        Assert.False(notFound.Headers.ContainsKey("Cache-Control"));

        var post = await host.SendAsync("/submit", method: "POST", devToolsHeader: false);
        Assert.Equal(200, post.Status);
        Assert.False(post.Headers.ContainsKey("Cache-Control"));
    }

    [Theory]
    [InlineData("Production", true, true)]
    [InlineData("Development", false, true)]
    [InlineData("Development", true, false)]
    public async Task Inactive_when_disabled_or_outside_development(
        string environment,
        bool devToolsEnabled,
        bool disableBrowserCache)
    {
        await using var host = await DevToolsTestHost.StartAsync(
            configure: o =>
            {
                o.DevTools.Enabled = devToolsEnabled;
                o.DevTools.DisableBrowserCache = disableBrowserCache;
            },
            environment: environment);

        var r = await host.SendAsync("/", devToolsHeader: false);
        Assert.Equal(200, r.Status);
        Assert.False(r.Headers.ContainsKey("Cache-Control"));
    }

    [Fact]
    public async Task Static_export_is_unaffected()
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var outDir = Path.Combine(host.Root, "export-out");
        var result = await host.Services.GetRequiredService<BevelStaticExporter>()
            .ExportAsync(outDir, TestContext.Current.CancellationToken);
        var html = await File.ReadAllTextAsync(Path.Combine(result.OutputDirectory, "index.html"),
            TestContext.Current.CancellationToken);
        Assert.DoesNotContain("no-store", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("bevel-devtools", html, StringComparison.OrdinalIgnoreCase);
    }
}
