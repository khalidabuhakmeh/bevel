using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bevel.Tests.DevTools;

public sealed class DevToolsModelTests
{
    [Fact]
    public void Defaults()
    {
        var o = new BevelOptions().DevTools;
        Assert.True(o.Enabled);
        Assert.True(o.Toolbar);
        Assert.Equal("/_bevel", o.Path);
        Assert.False(o.AllowRemote);
        Assert.Empty(o.AllowedHosts);
        Assert.Equal(TimeSpan.FromSeconds(2), o.PanelTimeout);
    }

    [Theory]
    [InlineData("/_bevel", "/_bevel")]
    [InlineData("/_bevel/", "/_bevel")]
    [InlineData("/tools/bevel", "/tools/bevel")]
    [InlineData("/a.b-c_d~e", "/a.b-c_d~e")]
    public void Path_accepts_safe_paths(string input, string expected)
    {
        Assert.Equal(expected, new BevelOptions { DevTools = { Path = input } }.DevTools.Path);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/")]
    [InlineData("_bevel")]
    [InlineData("/a/../b")]
    [InlineData("/..")]
    [InlineData("/a//b")]
    [InlineData("/a?x=1")]
    [InlineData("/a#x")]
    [InlineData("/a b")]
    [InlineData("/a\\b")]
    [InlineData("/%2e%2e")]
    [InlineData("/{x}")]
    [InlineData("http://x/_bevel")]
    public void Path_rejects_unsafe_paths(string input)
    {
        var ex = Assert.Throws<ArgumentException>(() => new BevelOptions().DevTools.Path = input);
        Assert.Contains("BevelOptions.DevTools.Path", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void PanelTimeout_must_be_positive(int seconds)
    {
        var o = new BevelOptions().DevTools;
        o.PanelTimeout = TimeSpan.FromSeconds(seconds);
        var ex = Assert.Throws<InvalidOperationException>(o.Validate);
        Assert.Contains("PanelTimeout", ex.Message);
    }

    [Fact]
    public void AllowedHosts_entries_are_validated()
    {
        var o = new BevelOptions().DevTools;
        o.AllowedHosts.Add("https://evil.example/x");
        Assert.Throws<InvalidOperationException>(o.Validate);
    }

    [Fact]
    public async Task Invalid_options_fail_at_startup_in_development_only()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DevToolsTestHost.StartAsync(o => o.DevTools.PanelTimeout = TimeSpan.Zero));
        // Not active in Production: nothing is validated or registered.
        await using var host = await DevToolsTestHost.StartAsync(o => o.DevTools.PanelTimeout = TimeSpan.Zero, "Production");
        Assert.Equal(404, (await host.SendAsync("/_bevel/api/v1/panels")).Status);
    }

    [Theory]
    [InlineData("bevel.routes", true)]
    [InlineData("structureddata.issues", true)]
    [InlineData("a1.b-c", true)]
    [InlineData("a.b.c", true)]
    [InlineData("routes", false)]
    [InlineData("Bevel.routes", false)]
    [InlineData("bevel.Routes", false)]
    [InlineData("bevel.", false)]
    [InlineData(".bevel", false)]
    [InlineData("bevel.-x", true)]
    [InlineData("bevel routes", false)]
    [InlineData("bevel.a_b", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void PanelId_validation(string? id, bool valid)
    {
        Assert.Equal(valid, DevToolsPanelId.IsValid(id));
    }

    [Fact]
    public void AddBevelDevToolsPanel_registers_scoped_once()
    {
        var services = new ServiceCollection();
        services.AddBevelDevToolsPanel<TypedPanel>().AddBevelDevToolsPanel<TypedPanel>();
        var d = Assert.Single(services);
        Assert.Equal(ServiceLifetime.Scoped, d.Lifetime);
        Assert.Equal(typeof(IBevelDevToolsPanel), d.ServiceType);
    }

    private sealed class TypedPanel : IBevelDevToolsPanel
    {
        public string Id => "test.typed";
        public string Title => "t";
        public int Order => 0;
        public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

        public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(DevToolsPanelResult.Ok());
        }
    }

    // ---- sanitizer ----

    [Fact]
    public void Safe_handles_null_and_escapes_control_characters()
    {
        Assert.Equal("", DevToolsText.Safe(null));
        Assert.Equal("a\\nb\\r\\tc\\u001Bd\\u0000", DevToolsText.Safe("a\nb\r\tc\u001Bd\0"));
        Assert.Equal("x\\u202Ey", DevToolsText.Safe("x\u202Ey"));
        Assert.Equal("a\\nb", DevToolsText.Safe("a\r\nb".Replace("\r\n", "\n")));
    }

    [Fact]
    public void Safe_caps_length()
    {
        var s = DevToolsText.Safe(new string('x', 5000), 50);
        Assert.Equal(50, s.Length);
        Assert.EndsWith("…", s);
        Assert.Equal("abc", DevToolsText.Safe("abc", 50));
        // Escapes count toward the cap.
        Assert.True(DevToolsText.Safe(new string('\n', 100), 10).Length <= 10);
    }

    [Fact]
    public void SafeMultiline_keeps_line_breaks()
    {
        Assert.Equal("a\nb\n\tc\\u0007", DevToolsText.SafeMultiline("a\r\nb\r\tc\a"));
    }

    [Fact]
    public void Safe_sanitizes_url_like_values_inside_text()
    {
        var s = DevToolsText.Safe("see https://user:tok@ci.example/run/1?token=abc#x and javascript://x/%0aalert(1) done");
        Assert.Contains("https://ci.example/run/1", s);
        Assert.DoesNotContain("tok", s);
        Assert.DoesNotContain("token", s);
        Assert.DoesNotContain("javascript", s);
        Assert.Contains("[url omitted]", s);
    }

    [Theory]
    [InlineData("https://user:tok@ci.example/run/1?token=abc#x", "https://ci.example/run/1")]
    [InlineData("http://example.com:8080/a/b?x=1", "http://example.com:8080/a/b")]
    [InlineData("https://example.com", "https://example.com/")]
    [InlineData("https://example.com:443/x", "https://example.com/x")]
    [InlineData("https://me.github.io/?utm=1", "https://me.github.io/")]
    [InlineData("http://[::1]:5000/x#y", "http://[::1]:5000/x")]
    [InlineData("  https://a.example/p  ", "https://a.example/p")]
    public void Url_Sanitize_keeps_scheme_host_port_path(string input, string expected)
    {
        Assert.Equal(expected, DevToolsUrl.Sanitize(input));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("JaVaScRiPt:alert(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("file:///etc/passwd")]
    [InlineData("ftp://example.com/x")]
    [InlineData("mailto:a@b.c")]
    [InlineData("//evil.example/x")]
    [InlineData("/relative")]
    [InlineData("not a url")]
    [InlineData("https://exa\nmple.com/")]
    [InlineData("https://example.com/a\\b")]
    [InlineData("")]
    [InlineData(null)]
    public void Url_Sanitize_omits_unsafe_values(string? input)
    {
        Assert.Null(DevToolsUrl.Sanitize(input));
    }

    [Fact]
    public void Url_Sanitize_caps_length()
    {
        Assert.Null(DevToolsUrl.Sanitize("https://example.com/" + new string('a', 2100)));
        Assert.NotNull(DevToolsUrl.Sanitize("https://example.com/" + new string('a', 100)));
    }

    [Theory]
    [InlineData("/about", "/about")]
    [InlineData("/about?x=1#y", "/about")]
    [InlineData("/", "/")]
    [InlineData("//evil.example", null)]
    [InlineData("/a/../b", null)]
    [InlineData("/a\\b", null)]
    [InlineData("/a\nb", null)]
    [InlineData("/a b", null)]
    [InlineData("about", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("", null)]
    public void Url_SanitizePath(string? input, string? expected)
    {
        Assert.Equal(expected, DevToolsUrl.SanitizePath(input));
    }

    [Theory]
    [InlineData("/x?a=1", "/x")]
    [InlineData("https://a.example/x?t=1", "https://a.example/x")]
    [InlineData("javascript:alert(1)", null)]
    public void Url_SanitizeLink(string input, string? expected)
    {
        Assert.Equal(expected, DevToolsUrl.SanitizeLink(input));
    }

    [Fact]
    public void ResultSanitizer_sanitizes_every_block_kind()
    {
        var result = new DevToolsPanelResult
        {
            Summary = "s\nx",
            Blocks =
            [
                new DevToolsKeyValueBlock([new("la\nbel", "v https://u:p@h.example/x?k=1", "javascript:alert(1)")], "t\n"),
                new DevToolsTableBlock(["c\n"], [[DevToolsCell.Link("l", "data:x"), DevToolsCell.Link("l2", "/ok?x=1")]]),
                new DevToolsBadgeListBlock([new("b\n")]),
                new DevToolsTextBlock("<b>x</b>\n"),
                new DevToolsLinkListBlock([new("a", "ftp://x/y"), new("b", "https://x.example/y?t=1")]),
                new DevToolsCodeBlock("l1\r\nl2\a", "c#\n")
            ]
        };
        var json = JsonSerializer.Serialize(Internal.Sanitize(result), DevToolsJsonForTests.Options);
        Assert.DoesNotContain("javascript:", json);
        Assert.DoesNotContain("ftp:", json);
        Assert.DoesNotContain("data:x", json);
        Assert.DoesNotContain("p@h", json);
        Assert.DoesNotContain("t=1", json);
        Assert.DoesNotContain("k=1", json);
        Assert.Contains("https://x.example/y", json);
        Assert.Contains("\"/ok\"", json);
    }

    private static class Internal
    {
        public static DevToolsPanelResult Sanitize(DevToolsPanelResult r) => DevToolsResultSanitizer.Sanitize(r);
    }

    private static class DevToolsJsonForTests
    {
        public static JsonSerializerOptions Options => DevToolsJson.Options;
    }

    [Fact]
    public void Json_uses_camelCase_string_enums_and_kind_discriminator_with_html_escaped()
    {
        var entry = new DevToolsPanelResult
        {
            Status = DevToolsPanelStatus.Warning, Freshness = DevToolsFreshness.LastExport,
            Blocks = [new DevToolsTextBlock("<script>alert(1)</script>"), new DevToolsCodeBlock("x")]
        };
        var json = JsonSerializer.Serialize(entry, DevToolsJson.Options);
        Assert.Contains("\"status\":\"warning\"", json);
        Assert.Contains("\"freshness\":\"lastExport\"", json);
        Assert.Contains("\"kind\":\"text\"", json);
        Assert.Contains("\"kind\":\"code\"", json);
        Assert.DoesNotContain("<script>", json);
    }
}
