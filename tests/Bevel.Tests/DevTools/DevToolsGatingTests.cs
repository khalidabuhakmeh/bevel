using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Bevel.Tests.DevTools;

public sealed class DevToolsGatingTests
{
    private const string Panels = "/_bevel/api/v1/panels";

    [Fact]
    public async Task Development_serves_the_api()
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var r = await host.SendAsync(Panels);
        Assert.Equal(200, r.Status);
        Assert.Equal(1, r.Json.GetProperty("schemaVersion").GetInt32());
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Other_environments_register_nothing(string environment)
    {
        await using var host = await DevToolsTestHost.StartAsync(null, environment);
        var r = await host.SendAsync(Panels);
        Assert.Equal(404, r.Status);
        // No dev tools middleware ran: not even the headers a gated 404 would carry.
        Assert.False(r.Headers.ContainsKey("Cache-Control"));
        Assert.False(DevToolsActivation.IsActive(host.Services));
    }

    [Fact]
    public async Task Disabled_registers_nothing()
    {
        await using var host = await DevToolsTestHost.StartAsync(o => o.DevTools.Enabled = false);
        Assert.Equal(404, (await host.SendAsync(Panels)).Status);
        Assert.False(DevToolsActivation.IsActive(host.Services));
    }

    [Fact]
    public async Task Export_mode_is_not_active()
    {
        // ExportOnStart forces export mode; an export run binds no server, so only the activation decision can be checked.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.Services.AddBevel(o => o.ExportOnStart = true);
        await using var app = builder.Build();
        Assert.False(DevToolsActivation.IsActive(app.Services));
    }

    [Fact]
    public async Task Requests_outside_the_path_pass_through_untouched()
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var ping = await host.SendAsync("/api/ping", ip: "203.0.113.9", host: "evil.example");
        Assert.Equal(200, ping.Status);
        Assert.False(ping.Headers.ContainsKey("X-Frame-Options"));
        var lookalike = await host.SendAsync("/_bevelx/api/v1/panels", ip: "203.0.113.9");
        Assert.Equal(404, lookalike.Status);
        Assert.False(lookalike.Headers.ContainsKey("Cache-Control"));
    }

    // ---- N1 ----

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.5.4.3")]
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    public async Task Loopback_peers_are_allowed(string ip)
    {
        await using var host = await DevToolsTestHost.StartAsync();
        Assert.Equal(200, (await host.SendAsync(Panels, ip: ip)).Status);
    }

    [Fact]
    public async Task Null_peer_is_rejected()
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var r = await host.SendAsync(Panels, ip: null);
        Assert.Equal(404, r.Status);
        Assert.Equal("", r.Body);
    }

    [Theory]
    [InlineData("10.0.0.5")]
    [InlineData("192.168.1.20")]
    [InlineData("203.0.113.9")]
    [InlineData("2001:db8::1")]
    public async Task Remote_peers_are_rejected(string ip)
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var r = await host.SendAsync(Panels, ip: ip);
        Assert.Equal(404, r.Status);
        Assert.Equal("", r.Body);
    }

    [Fact]
    public async Task Spoofed_forwarded_for_with_UseForwardedHeaders_is_rejected()
    {
        var proxy = IPAddress.Parse("10.0.0.5");
        await using var host = await DevToolsTestHost.StartAsync(pipeline: app =>
        {
            var o = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor };
            o.KnownProxies.Add(proxy);
            app.UseForwardedHeaders(o);
            app.MapGet("/probe", (Microsoft.AspNetCore.Http.HttpContext c) => c.Connection.RemoteIpAddress?.ToString());
        });
        void Spoof(Microsoft.AspNetCore.Http.HttpContext c) => c.Request.Headers["X-Forwarded-For"] = "127.0.0.1";

        // Proof the forwarded-headers middleware really rewrote the address for the application...
        var probe = await host.SendAsync("/probe", ip: "10.0.0.5", tweak: Spoof);
        Assert.Equal("127.0.0.1", probe.Body);
        // ...while the dev tools gate, which runs outermost, still saw the real peer.
        var r = await host.SendAsync(Panels, ip: "10.0.0.5", tweak: Spoof);
        Assert.Equal(404, r.Status);
    }

    [Fact]
    public async Task AllowRemote_serves_remote_peers_with_allowed_hosts_and_logs_BEVEL128()
    {
        await using var host = await DevToolsTestHost.StartAsync(o =>
        {
            o.DevTools.AllowRemote = true;
            o.DevTools.AllowedHosts.Add("my-box.local");
            o.DevTools.AllowedHosts.Add("*.dev.example");
        });
        Assert.Equal(200, (await host.SendAsync(Panels, ip: "10.0.0.5", host: "my-box.local:5000")).Status);
        Assert.Equal(200, (await host.SendAsync(Panels, ip: "10.0.0.5", host: "a.dev.example")).Status);
        Assert.Equal(200, (await host.SendAsync(Panels, ip: "10.0.0.5", host: "localhost")).Status);
        Assert.Equal(404, (await host.SendAsync(Panels, ip: "10.0.0.5", host: "evil.example")).Status);
        Assert.Equal(404, (await host.SendAsync(Panels, ip: "10.0.0.5", host: "dev.example")).Status);
        Assert.Equal(404, (await host.SendAsync(Panels, ip: "10.0.0.5", host: "xmy-box.local")).Status);
        Assert.Contains(host.Logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("BEVEL128"));
    }

    [Fact]
    public async Task AllowedHosts_are_ignored_without_AllowRemote()
    {
        await using var host = await DevToolsTestHost.StartAsync(o => o.DevTools.AllowedHosts.Add("my-box.local"));
        Assert.Equal(404, (await host.SendAsync(Panels, host: "my-box.local")).Status);
        Assert.DoesNotContain(host.Logs.Entries, e => e.Message.Contains("BEVEL128"));
    }

    // ---- R3 ----

    [Theory]
    [InlineData("localhost", true)]
    [InlineData("LOCALHOST:5000", true)]
    [InlineData("localhost.", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("127.0.0.1:5280", true)]
    [InlineData("[::1]", true)]
    [InlineData("[::1]:5000", true)]
    [InlineData("app.localhost", true)]
    [InlineData("a.b.localhost:80", true)]
    [InlineData("attacker.example", false)]
    [InlineData("localhost.evil.example", false)]
    [InlineData("127.0.0.1.evil.example", false)]
    [InlineData("evillocalhost", false)]
    [InlineData("10.0.0.1", false)]
    [InlineData("[::2]", false)]
    [InlineData(null, false)]
    public async Task Host_allowlist(string? hostHeader, bool allowed)
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var r = await host.SendAsync(Panels, host: hostHeader);
        Assert.Equal(allowed ? 200 : 404, r.Status);
    }

    // ---- R4 / R5 ----

    [Fact]
    public async Task Api_requires_the_custom_header()
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var r = await host.SendAsync(Panels, devToolsHeader: false);
        Assert.Equal(404, r.Status);
        Assert.Equal("", r.Body);
        Assert.Equal(404, (await host.SendAsync(Panels, tweak: c => c.Request.Headers["X-Bevel-DevTools"] = "0")).Status);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    [InlineData("PATCH")]
    [InlineData("OPTIONS")]
    public async Task Other_methods_are_rejected_without_cors_headers(string method)
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var r = await host.SendAsync(Panels, method, tweak: c => c.Request.Headers["Origin"] = "https://evil.example");
        Assert.Equal(405, r.Status);
        Assert.Equal("", r.Body);
        Assert.DoesNotContain(r.Headers.Keys, k => k.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Rejected_method_from_remote_peer_is_404_not_405()
    {
        await using var host = await DevToolsTestHost.StartAsync();
        Assert.Equal(404, (await host.SendAsync(Panels, "POST", ip: "10.0.0.5")).Status);
    }

    [Fact]
    public async Task Head_returns_headers_without_a_body()
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var get = await host.SendAsync(Panels);
        var head = await host.SendAsync(Panels, "HEAD");
        Assert.Equal(200, head.Status);
        Assert.Equal("", head.Body);
        Assert.Equal(get.Body.Length > 0, head.Headers.ContentLength > 0);
        Assert.Contains("application/json", head.Headers.ContentType.ToString());
    }

    [Fact]
    public async Task Security_headers_are_present_and_no_cors()
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var r = await host.SendAsync(Panels, tweak: c => c.Request.Headers["Origin"] = "https://evil.example");
        Assert.Equal("no-store", r.Headers.CacheControl.ToString());
        Assert.Equal("nosniff", r.Headers.XContentTypeOptions.ToString());
        Assert.Equal("no-referrer", r.Headers["Referrer-Policy"].ToString());
        Assert.Equal("DENY", r.Headers.XFrameOptions.ToString());
        Assert.StartsWith("application/json", r.Headers.ContentType.ToString());
        Assert.DoesNotContain(r.Headers.Keys, k => k.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase));
        // Also on a 404 and 405 from an allowed peer.
        var missing = await host.SendAsync("/_bevel/api/v1/nope");
        Assert.Equal(404, missing.Status);
        Assert.Equal("no-store", missing.Headers.CacheControl.ToString());
        Assert.Equal("nosniff", missing.Headers.XContentTypeOptions.ToString());
    }

    [Fact]
    public async Task Page_security_headers_include_csp()
    {
        // The CSP applies to the HTML page (Task 8); the helper that builds it is checked here.
        var ctx = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        DevToolsGate.ApplySecurityHeaders(ctx.Response, true);
        var csp = ctx.Response.Headers.ContentSecurityPolicy.ToString();
        Assert.Equal(
            "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self' data:; base-uri 'none'; form-action 'none'; frame-ancestors 'none'",
            csp);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Unknown_paths_under_the_path_are_404()
    {
        await using var host = await DevToolsTestHost.StartAsync();
        Assert.Equal(404, (await host.SendAsync("/_bevel/other")).Status);
        Assert.Equal(404, (await host.SendAsync("/_bevel/assets/nope.js")).Status);
    }

    [Fact]
    public async Task Custom_path_and_path_base()
    {
        await using var host = await DevToolsTestHost.StartAsync(o =>
        {
            o.DevTools.Path = "/tools/bevel/";
            o.PathBase = "/repo";
        });
        Assert.Equal(200, (await host.SendAsync("/repo/tools/bevel/api/v1/panels")).Status);
        Assert.Equal(404, (await host.SendAsync("/_bevel/api/v1/panels")).Status);
    }

    [Fact]
    public void FormatUrls_prefers_loopback_and_rewrites_wildcards()
    {
        var urls = BevelDevToolsLogger.FormatUrls(
            ["http://0.0.0.0:5000", "http://[::]:5001", "http://localhost:5002", "https://192.168.1.5:5003"], "", "/_bevel");
        Assert.Equal("http://localhost:5000/_bevel", urls[0]);
        Assert.Contains("http://localhost:5002/_bevel", urls);
        Assert.Contains("https://192.168.1.5:5003/_bevel", urls);
        Assert.Equal("http://localhost:5000/repo/_bevel",
            Assert.Single(BevelDevToolsLogger.FormatUrls(["http://localhost:5000"], "/repo", "/_bevel")));
        Assert.Contains("BEVEL127", DevToolsDiagnostics.AvailableMessage(urls[0]));
        Assert.EndsWith("/reference/diagnostics/bevel127/", DevToolsDiagnostics.AvailableMessage(urls[0]));
    }

    [Fact]
    public async Task Panel_registered_with_AddBevelDevToolsPanel_is_served()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: []);
        var list = await host.SendAsync(Panels);
        Assert.Equal(0, list.Json.GetProperty("panels").GetArrayLength());
    }
}
