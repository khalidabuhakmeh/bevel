using System.Reflection;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace Bevel.Tests.DevTools;

public sealed class DevToolsAssetsTests
{
    internal static string ReadResource(string name)
    {
        using var s = typeof(BevelOptions).Assembly.GetManifestResourceStream(name)!;
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    [Fact]
    public void Every_allowlisted_asset_exists_as_an_embedded_resource()
    {
        foreach (var name in DevToolsAssets.Names)
        {
            var resource = DevToolsAssets.ResourceName(name)!;
            Assert.NotNull(typeof(BevelOptions).Assembly.GetManifestResourceStream(resource));
        }
    }

    [Theory]
    [InlineData("toolbar.js", "text/javascript; charset=utf-8")]
    [InlineData("devtools.css", "text/css; charset=utf-8")]
    public async Task Serves_with_type_etag_and_security_headers(string name, string type)
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var r = await host.SendAsync("/_bevel/assets/" + name, devToolsHeader: false);
        Assert.Equal(200, r.Status);
        Assert.Equal(type, r.Headers.ContentType);
        Assert.False(string.IsNullOrEmpty(r.Headers.ETag));
        Assert.Equal("no-store", r.Headers.CacheControl);
        Assert.Equal("nosniff", r.Headers.XContentTypeOptions);
        Assert.Equal("no-referrer", r.Headers["Referrer-Policy"]);
        Assert.Equal("DENY", r.Headers.XFrameOptions);
        Assert.NotEmpty(r.Body);

        var again = await host.SendAsync("/_bevel/assets/" + name, devToolsHeader: false,
            tweak: c => c.Request.Headers.IfNoneMatch = new StringValues(r.Headers.ETag.ToString()));
        Assert.Equal(304, again.Status);
    }

    [Theory]
    [InlineData("/_bevel/assets/nope.js")]
    [InlineData("/_bevel/assets/")]
    [InlineData("/_bevel/assets/Toolbar.js")]
    [InlineData("/_bevel/assets/..%2fBevel.dll")]
    [InlineData("/_bevel/assets/Bevel.DevTools.toolbar.js")]
    [InlineData("/_bevel/assets/toolbar.js/x")]
    public async Task Unknown_names_are_404(string path)
    {
        await using var host = await DevToolsTestHost.StartAsync();
        Assert.Equal(404, (await host.SendAsync(path, devToolsHeader: false)).Status);
    }

    [Fact]
    public async Task Remote_peer_gets_404_for_assets()
    {
        await using var host = await DevToolsTestHost.StartAsync();
        Assert.Equal(404, (await host.SendAsync("/_bevel/assets/toolbar.js", ip: "203.0.113.5", devToolsHeader: false)).Status);
    }

    [Fact]
    public void Toolbar_js_never_parses_html_or_evals()
    {
        var js = ReadResource("Bevel.DevTools.toolbar.js");
        foreach (var banned in new[] { "innerHTML", "insertAdjacentHTML", "outerHTML", "eval(", "new Function", "document.write", "setTimeout(\"", "srcdoc", "DOMParser", "createContextualFragment" })
            Assert.DoesNotContain(banned, js);
    }

    [Fact]
    public void Toolbar_js_sends_the_api_header()
    {
        Assert.Contains("\"X-Bevel-DevTools\": \"1\"", ReadResource("Bevel.DevTools.toolbar.js"));
    }

    [Fact]
    public void Toolbar_js_reloads_on_picture_image_asset_changes()
    {
        var js = ReadResource("Bevel.DevTools.toolbar.js");
        Assert.Contains("picture source[srcset]", js);
        Assert.Contains("img.closest(\"picture\")", js);
        Assert.Contains("reloadReason = reloadReason || \"image\"", js);
    }

    [Fact]
    public void Css_ships_no_fonts_or_remote_urls()
    {
        var css = ReadResource("Bevel.DevTools.devtools.css");
        Assert.DoesNotContain("@font-face", css);
        Assert.DoesNotContain("http://", css);
        Assert.DoesNotContain("url(", css);
    }
}
