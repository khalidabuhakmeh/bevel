using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bevel.Tests.DevTools;

public sealed class CorePanelsTests
{
    private const string AuthorSentinel = "SENTINEL-AUTHOR-Ada-Lovelace";
    private const string HostSentinel = "sentinel-host.example";

    private static BevelBuildInfo Info(bool enabled = true) => new()
    {
        Enabled = enabled,
        Version = "1.2.3",
        RepositoryUrl = "https://user:tok@github.example/o/r?token=abc#x",
        Git = new BevelGitInfo
        {
            Hash = "abc1234def5678", Branch = "main", IsDirty = true, AuthorName = AuthorSentinel,
            Subject = "fix\nthing", CommitUrl = "https://github.example/o/r/commit/abc?token=zzz"
        },
        Ci = new BevelCiInfo { Provider = "GitHub", RunNumber = "7", RunUrl = "https://ci.example/run/1?token=SECRETQ" }
    };

    private static Task<DevToolsTestHost> Start(BevelBuildInfo? info = null, Action<BevelOptions>? configure = null) =>
        DevToolsTestHost.StartAsync(configure, panels: [], corePanels: true,
            configureServices: s =>
            {
                if (info is not null) s.AddSingleton(info);
            });

    private static JsonElement Panel(DevToolsResponse r, string id) =>
        r.Json.GetProperty("panels").EnumerateArray().Single(p => p.GetProperty("id").GetString() == id);

    [Fact]
    public async Task Site_returns_all_core_panels_well_formed()
    {
        await using var host = await Start(Info());
        var r = await host.SendAsync("/_bevel/api/v1/site");
        Assert.Equal(200, r.Status);
        var ids = r.Json.GetProperty("panels").EnumerateArray().Select(p => p.GetProperty("id").GetString()!).ToArray();
        Assert.Equal(["bevel.build", "bevel.routes", "bevel.data", "bevel.config", "bevel.export", "bevel.diagnostics"],
            ids);
        foreach (var p in r.Json.GetProperty("panels").EnumerateArray())
        {
            Assert.NotEqual("error", p.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Array, p.GetProperty("blocks").ValueKind);
            Assert.True(p.GetProperty("blocks").GetArrayLength() > 0, p.GetProperty("id").GetString());
        }
    }

    [Fact]
    public async Task Build_panel_summary_and_allowlist()
    {
        await using var host = await Start(Info());
        var r = await host.SendAsync("/_bevel/api/v1/panels/bevel.build");
        var p = r.Json.GetProperty("panels")[0];
        Assert.Equal("abc1234 · main · dirty", p.GetProperty("summary").GetString());
        Assert.DoesNotContain(AuthorSentinel, r.Body);
        Assert.DoesNotContain("SECRETQ", r.Body);
        Assert.DoesNotContain("tok@", r.Body);
        Assert.DoesNotContain("token=", r.Body);
        Assert.Contains("https://ci.example/run/1", r.Body);
        Assert.Contains("fix\\\\nthing", r.Body);
    }

    [Fact]
    public async Task Build_panel_unavailable_without_build_info()
    {
        await using var host = await Start(null);
        var r = await host.SendAsync("/_bevel/api/v1/panels/bevel.build");
        var p = r.Json.GetProperty("panels")[0];
        Assert.Equal("unavailable", p.GetProperty("status").GetString());
        Assert.Contains("BevelBuildInfo", r.Body);

        await using var host2 = await Start(Info(false));
        var r2 = await host2.SendAsync("/_bevel/api/v1/panels/bevel.build");
        Assert.Equal("unavailable", r2.Json.GetProperty("panels")[0].GetProperty("status").GetString());
    }

    [Fact]
    public async Task Routes_site_never_includes_item_payloads_and_links_include_pathbase()
    {
        await using var host = await Start(null, o => o.PathBase = "/blog");
        var r = await host.SendAsync("/_bevel/api/v1/panels/bevel.routes");
        Assert.DoesNotContain("Body of first article", r.Body);
        Assert.DoesNotContain("First Article", r.Body);
        Assert.Contains("/blog/posts/first", r.Body);
        Assert.Contains("TestPostPage", r.Body);
        Assert.Contains("TestBlogArticle", r.Body);
    }

    [Fact]
    public async Task Routes_page_scope_matches_or_is_unavailable()
    {
        await using var host = await Start();
        var page = await host.SendAsync("/_bevel/api/v1/page?path=/posts/first");
        var routes = Panel(page, "bevel.routes");
        Assert.Equal("ok", routes.GetProperty("status").GetString());
        Assert.Contains("/posts/first", routes.GetRawText());
        Assert.DoesNotContain("Body of first article", page.Body);
        var other = await host.SendAsync("/_bevel/api/v1/page?path=/nope");
        var u = Panel(other, "bevel.routes");
        Assert.Equal("unavailable", u.GetProperty("status").GetString());
        Assert.Contains("Not a Bevel route", u.GetRawText());
    }

    [Fact]
    public async Task Config_is_an_allowlist_with_sanitized_url_and_redacted_hosts()
    {
        await using var host = await Start(null, o =>
        {
            o.SiteUrl = "https://example.com/?token=SECRETQ";
            o.DevTools.AllowedHosts.Add(HostSentinel);
        });
        var r = await host.SendAsync("/_bevel/api/v1/panels/bevel.config");
        Assert.DoesNotContain(HostSentinel, r.Body);
        Assert.DoesNotContain("SECRETQ", r.Body);
        Assert.Contains("1 configured", r.Body);
        Assert.Contains("https://example.com/", r.Body);
        Assert.Contains("OutputStyle", r.Body);
    }

    [Fact]
    public async Task Diagnostics_lists_other_panels_without_recursing()
    {
        await using var host = await Start(Info());
        var r = await host.SendAsync("/_bevel/api/v1/panels/bevel.diagnostics");
        var text = r.Json.GetProperty("panels")[0].GetProperty("blocks").GetRawText();
        Assert.Contains("bevel.routes", text);
        Assert.Contains("bevel.build", text);
        Assert.DoesNotContain("bevel.diagnostics", text);
    }

    [Fact]
    public async Task Diagnostics_reports_warning_when_a_panel_fails()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels:
        [
            new LambdaPanel("test.boom", get: (_, _) => throw new InvalidOperationException("x"))
        ], corePanels: true);
        var r = await host.SendAsync("/_bevel/api/v1/panels/bevel.diagnostics");
        var p = r.Json.GetProperty("panels")[0];
        Assert.Equal("warning", p.GetProperty("status").GetString());
        Assert.True(p.GetProperty("count").GetInt32() >= 1);
    }
}
