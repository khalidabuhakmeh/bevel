using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Bevel.Tests.DevTools;

public sealed class DevToolsPageTests
{
    private const string Evil = "<script>alert(1)</script>\"'&";

    private static IEnumerable<IBevelDevToolsPanel> Panels() =>
    [
        new LambdaPanel("test.site", DevToolsPanelScope.Site, 1, (_, _) => ValueTask.FromResult(new DevToolsPanelResult
        {
            Summary = "site sum",
            Freshness = DevToolsFreshness.LastExport,
            AsOf = new DateTimeOffset(2026, 12, 3, 10, 30, 0, TimeSpan.Zero),
            Count = 7,
            Blocks =
            [
                new DevToolsKeyValueBlock([new("Key", "val<b>", "https://example.com/x"), new("Bad", "v", "javascript:alert(1)")], "KV title"),
                new DevToolsBadgeListBlock([new("one", DevToolsTone.Success)], "Badges"),
                new DevToolsLinkListBlock([new("A link", "/posts/a")]),
                new DevToolsCodeBlock("{ \"a\": 1 }"),
                new DevToolsTextBlock("plain text")
            ]
        })),
        new LambdaPanel("test.page", DevToolsPanelScope.Page, 2, (c, _) => ValueTask.FromResult(DevToolsPanelResult.Ok("on " + c.PagePath,
            new DevToolsTextBlock("page panel for " + c.PagePath)))),
        new LambdaPanel("test.both", DevToolsPanelScope.Both, 3, (_, _) => ValueTask.FromResult(new DevToolsPanelResult
        {
            Freshness = DevToolsFreshness.Unknown,
            Blocks =
            [
                new DevToolsTableBlock(["Route", "State"],
                [
                    [DevToolsCell.Mono("/posts/" + Evil), DevToolsCell.Badge(Evil, DevToolsTone.Error)],
                    [DevToolsCell.Link("lnk", "https://example.com/p?token=abc"), DevToolsCell.Plain(Evil)]
                ], Evil)
            ]
        })),
        new LambdaPanel("test.boom", DevToolsPanelScope.Site, 4, (_, _) => throw new InvalidOperationException("secret detail")),
        new LambdaPanel("test.hostile", DevToolsPanelScope.Site, 5, (_, _) => ValueTask.FromResult(DevToolsPanelResult.Ok(Evil, new DevToolsTextBlock(Evil))))
    ];

    [Fact]
    public async Task Site_page_renders_all_site_and_both_panels_with_headers()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: Panels());
        foreach (var url in new[] { "/_bevel", "/_bevel/" })
        {
            var r = await host.SendAsync(url, devToolsHeader: false);
            Assert.Equal(200, r.Status);
            Assert.StartsWith("text/html", r.Headers.ContentType.ToString());
            Assert.StartsWith("<!DOCTYPE html>", r.Body.TrimStart());
            Assert.Contains("id=\"panel-test-site\"", r.Body);
            Assert.Contains("id=\"panel-test-both\"", r.Body);
            Assert.Contains("id=\"panel-test-boom\"", r.Body);
            Assert.DoesNotContain("panel-test-page", r.Body); // page-scoped only
            Assert.Contains("href=\"#panel-test-site\"", r.Body);
            Assert.Contains("href=\"/_bevel/assets/devtools.css\"", r.Body);
            Assert.Contains("src=\"/_bevel/assets/toolbar.js\"", r.Body);
            Assert.Contains("last export", r.Body);
            Assert.Contains("2026-12-03 10:30 UTC", r.Body);
            Assert.Contains("href=\"https://example.com/x\"", r.Body);
            Assert.Contains("href=\"/posts/a\"", r.Body);
            Assert.DoesNotContain("javascript:", r.Body);
            Assert.DoesNotContain("token=abc", r.Body);
            Assert.Contains("data-bevel-filterable", r.Body);
            Assert.Contains("default-src 'none'", r.Headers.ContentSecurityPolicy.ToString());
            Assert.Contains("script-src 'self'", r.Headers.ContentSecurityPolicy.ToString());
            Assert.Equal("no-store", r.Headers.CacheControl);
            Assert.Equal("DENY", r.Headers.XFrameOptions);
        }
    }

    [Fact]
    public async Task Page_has_no_inline_script_or_style()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: Panels());
        var body = (await host.SendAsync("/_bevel", devToolsHeader: false)).Body;
        Assert.DoesNotContain("<style", body);
        Assert.DoesNotContain(" style=", body);
        Assert.DoesNotContain(" onclick=", body);
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(body, "<script[^>]*>"))
            Assert.Contains("src=", m.Value);
    }

    [Fact]
    public async Task Hostile_values_are_encoded()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: Panels());
        var body = (await host.SendAsync("/_bevel", devToolsHeader: false)).Body;
        Assert.DoesNotContain("<script>alert(1)", body);
        Assert.DoesNotContain("<b>", body);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", body);
        Assert.Contains("val&lt;b&gt;", body);
    }

    [Fact]
    public async Task Throwing_panel_renders_an_error_card_and_others_still_render()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: Panels());
        var body = (await host.SendAsync("/_bevel", devToolsHeader: false)).Body;
        Assert.Contains("bv-card bv-card--error", body);
        Assert.Contains("Panel failed", body);
        Assert.DoesNotContain("secret detail", body);
        Assert.Contains("plain text", body);
    }

    [Fact]
    public async Task Routes_deep_link_renders_page_panels_and_route_summary()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: Panels());
        var r = await host.SendAsync("/_bevel/routes?path=" + Uri.EscapeDataString("/posts/hello/"), devToolsHeader: false);
        Assert.Equal(200, r.Status);
        Assert.Contains("id=\"panel-test-page\"", r.Body);
        Assert.Contains("id=\"panel-test-both\"", r.Body);
        Assert.DoesNotContain("panel-test-site", r.Body);
        Assert.Contains("default-src 'none'", r.Headers.ContentSecurityPolicy.ToString());
    }

    [Fact]
    public async Task Routes_unknown_path_says_not_a_bevel_route_and_hostile_path_is_encoded()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: Panels());
        var r = await host.SendAsync("/_bevel/routes?path=" + Uri.EscapeDataString("/nope/<img src=x onerror=alert(1)>"), devToolsHeader: false);
        Assert.Equal(200, r.Status);
        Assert.Contains("not a Bevel route", r.Body);
        Assert.DoesNotContain("<img", r.Body);
        Assert.Contains("&lt;img", r.Body);
    }

    [Theory]
    [InlineData("/_bevel/routes")]
    [InlineData("/_bevel/routes?path=nope")]
    [InlineData("/_bevel/routes?path=/a/../b")]
    public async Task Routes_without_a_valid_path_is_400(string url)
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: Panels());
        var r = await host.SendAsync(url, devToolsHeader: false);
        Assert.Equal(400, r.Status);
        Assert.Contains("default-src 'none'", r.Headers.ContentSecurityPolicy.ToString());
    }

    [Fact]
    public async Task Page_is_gated_like_the_api()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: Panels());
        Assert.Equal(404, (await host.SendAsync("/_bevel", ip: "203.0.113.5", devToolsHeader: false)).Status);
        Assert.Equal(404, (await host.SendAsync("/_bevel", host: "attacker.example", devToolsHeader: false)).Status);
        Assert.Equal(405, (await host.SendAsync("/_bevel", "POST", devToolsHeader: false)).Status);
        Assert.Equal(404, (await host.SendAsync("/_bevel/other", devToolsHeader: false)).Status);
        await using var prod = await DevToolsTestHost.StartAsync(environment: "Production", panels: Panels());
        Assert.Equal(404, (await prod.SendAsync("/_bevel", devToolsHeader: false)).Status);
    }

    [Fact]
    public async Task Pathbase_links_use_the_request_path_base()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: Panels());
        var r = await host.SendAsync("/_bevel", devToolsHeader: false, tweak: c => c.Request.PathBase = "/app");
        Assert.Contains("href=\"/app/_bevel/assets/devtools.css\"", r.Body);
        await using var configured = await DevToolsTestHost.StartAsync(o => o.PathBase = "/repo", panels: Panels());
        var r2 = await configured.SendAsync("/repo/_bevel", devToolsHeader: false);
        Assert.Contains("href=\"/repo/_bevel/assets/devtools.css\"", r2.Body);
    }

    [Fact]
    public async Task Header_links_back_to_the_site_or_the_page_and_keeps_path_base()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: Panels());
        var site = await host.SendAsync("/_bevel", devToolsHeader: false);
        Assert.Contains("<a class=\"bv-back\" href=\"/\">Back to site</a>", site.Body);

        var page = await host.SendAsync("/_bevel/routes?path=" + Uri.EscapeDataString("/posts/hello/"), devToolsHeader: false);
        Assert.Matches("<a class=\"bv-back\" href=\"/posts/hello/?\">Back to page</a>", page.Body);

        var hostile = await host.SendAsync("/_bevel/routes?path=" + Uri.EscapeDataString("/x\"><script>"), devToolsHeader: false);
        Assert.DoesNotContain("<script>", hostile.Body);

        await using var configured = await DevToolsTestHost.StartAsync(o => o.PathBase = "/repo", panels: Panels());
        var r = await configured.SendAsync("/repo/_bevel", devToolsHeader: false);
        Assert.Contains("<a class=\"bv-back\" href=\"/repo/\">Back to site</a>", r.Body);
        var p = await configured.SendAsync("/repo/_bevel/routes?path=" + Uri.EscapeDataString("/posts/hello/"), devToolsHeader: false);
        Assert.Matches("<a class=\"bv-back\" href=\"/repo/posts/hello/?\">Back to page</a>", p.Body);
    }
}

public sealed class BevelDevToolsComponentTests
{
    private static async Task<string> RenderAsync(DevToolsTestHost host, string? ip = "127.0.0.1", string? nonce = null, bool noContext = false)
    {
        using var scope = host.Services.CreateScope();
        var accessor = host.Services.GetRequiredService<IHttpContextAccessor>();
        var ctx = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        ctx.Request.Host = new HostString("localhost");
        if (ip is not null) ctx.Connection.RemoteIpAddress = System.Net.IPAddress.Parse(ip);
        if (nonce is not null) ctx.Items["csp-nonce"] = nonce;
        accessor.HttpContext = noContext ? null : ctx;
        try
        {
            return await host.Services.GetRequiredService<BevelRazorRenderer>()
                .RenderAsync<BevelDevTools>(requestServices: scope.ServiceProvider);
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    [Fact]
    public async Task Renders_the_tag_in_development_for_loopback()
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var html = await RenderAsync(host, nonce: "n\"1");
        Assert.Contains("src=\"/_bevel/assets/toolbar.js\"", html);
        Assert.Contains("data-api=\"/_bevel/api/v1\"", html);
        Assert.Contains("nonce=\"n&quot;1\"", html);
    }

    [Fact]
    public async Task Renders_nothing_in_production_for_remote_peers_and_without_a_request()
    {
        await using (var prod = await DevToolsTestHost.StartAsync(environment: "Production"))
            Assert.Equal("", (await RenderAsync(prod)).Trim());
        await using var host = await DevToolsTestHost.StartAsync();
        Assert.Equal("", (await RenderAsync(host, ip: "203.0.113.5")).Trim());
        Assert.Equal("", (await RenderAsync(host, noContext: true)).Trim());
    }

    [Fact]
    public async Task Renders_nothing_when_disabled()
    {
        await using var host = await DevToolsTestHost.StartAsync(o => o.DevTools.Enabled = false);
        Assert.Equal("", (await RenderAsync(host)).Trim());
    }
}
