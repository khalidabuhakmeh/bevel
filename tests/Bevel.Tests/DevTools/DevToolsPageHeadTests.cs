using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Bevel.Tests.DevTools;

/// <summary>The page head block is data-free; the toolbar reads the open page in the browser.</summary>
public sealed class DevToolsPageHeadTests
{
    private static DevToolsPanelResult San(params DevToolsBlock[] blocks) =>
        DevToolsResultSanitizer.Sanitize(new DevToolsPanelResult { Blocks = blocks });

    [Fact]
    public void Json_shape_is_kind_and_variant_only()
    {
        var json = JsonSerializer.Serialize(San(new DevToolsPageHeadBlock(DevToolsPageHeadVariant.SocialImage),
            new DevToolsPageHeadBlock(DevToolsPageHeadVariant.Meta)), DevToolsJson.Options);
        using var doc = JsonDocument.Parse(json);
        var blocks = doc.RootElement.GetProperty("blocks");
        Assert.Equal("pageHead", blocks[0].GetProperty("kind").GetString());
        Assert.Equal("socialImage", blocks[0].GetProperty("variant").GetString());
        Assert.Equal("meta", blocks[1].GetProperty("variant").GetString());
        Assert.Equal(3, blocks[0].EnumerateObject().Count()); // kind, variant, localCardPaths (null unless the panel supplied some)
        Assert.Equal(JsonValueKind.Null, blocks[0].GetProperty("localCardPaths").ValueKind);
        Assert.Equal(JsonValueKind.Null, blocks[1].GetProperty("localCardPaths").ValueKind);
    }

    [Fact]
    public void Local_card_paths_are_kept_only_for_the_social_image_variant_and_only_when_site_relative()
    {
        List<string> input = ["/cards/home.png", "/cards/home.png", "https://evil.example/x.png", "//evil/x.png", "/a/../b.png", "/ok.png?x=1", "javascript:1", new string('/', 1) + new string('a', 400)];
        var social = Assert.IsType<DevToolsPageHeadBlock>(San(new DevToolsPageHeadBlock(DevToolsPageHeadVariant.SocialImage, input)).Blocks.Single());
        Assert.Equal(["/cards/home.png"], social.LocalCardPaths);
        var json = JsonSerializer.Serialize(San(new DevToolsPageHeadBlock(DevToolsPageHeadVariant.SocialImage, ["/c.png"])), DevToolsJson.Options);
        Assert.Contains("\"localCardPaths\":[\"/c.png\"]", json);
        var meta = Assert.IsType<DevToolsPageHeadBlock>(San(new DevToolsPageHeadBlock(DevToolsPageHeadVariant.Meta, ["/cards/home.png"])).Blocks.Single());
        Assert.Null(meta.LocalCardPaths);
    }

    [Fact]
    public void Local_card_paths_are_capped_at_64()
    {
        var many = Enumerable.Range(0, 200).Select(i => "/c/" + i + ".png").ToList();
        var b = Assert.IsType<DevToolsPageHeadBlock>(San(new DevToolsPageHeadBlock(DevToolsPageHeadVariant.SocialImage, many)).Blocks.Single());
        Assert.Equal(64, b.LocalCardPaths!.Count);
    }

    [Fact]
    public void Unknown_variant_is_dropped()
    {
        Assert.Empty(San(new DevToolsPageHeadBlock((DevToolsPageHeadVariant)99)).Blocks);
    }

    [Fact]
    public async Task Bevel_page_shows_only_fixed_placeholder_text()
    {
        var panel = new LambdaPanel("test.head", DevToolsPanelScope.Both, 0, (_, _) => ValueTask.FromResult(new DevToolsPanelResult
        {
            Blocks = [new DevToolsPageHeadBlock(DevToolsPageHeadVariant.Meta), new DevToolsPageHeadBlock(DevToolsPageHeadVariant.SocialImage)]
        }));
        await using var host = await DevToolsTestHost.StartAsync(panels: [panel]);
        var body = (await host.SendAsync("/_bevel", devToolsHeader: false)).Body;
        Assert.Contains("Open the page to see its head tags in the toolbar.", body);
        Assert.Contains("Open the page to see the card it uses in the toolbar.", body);
    }

    [Fact]
    public void Site_info_keeps_only_a_sanitized_origin_and_validated_paths()
    {
        var http = new DefaultHttpContext();
        http.Request.PathBase = "/dev base";
        var o = new BevelOptions { SiteUrl = "https://user:pw@Example.com:8443/ignored?q=1#f", PathBase = "/bevel/" };
        var info = DevToolsSiteInfo.From(o, http.Request);
        Assert.Equal("https://example.com:8443", info.Origin);
        Assert.Equal("/bevel", info.Path);
        Assert.Equal("/bevel", info.PathBase);

        var none = DevToolsSiteInfo.From(new BevelOptions(), http.Request);
        Assert.Null(none.Origin);
        Assert.Equal("", none.Path);
        Assert.Equal("", none.PathBase); // "/dev base" fails validation
    }

    [Fact]
    public void Script_tag_html_encodes_the_site_attributes_and_omits_empty_ones()
    {
        var tag = DevToolsScriptTag.Render("/_bevel", null, new DevToolsSiteInfo("https://a.example", "/b\"<x>", "/c&d"));
        Assert.Contains("data-site-origin=\"https://a.example\"", tag);
        Assert.Contains("data-site-path=\"/b&quot;&lt;x&gt;\"", tag);
        Assert.Contains("data-path-base=\"/c&amp;d\"", tag);
        var bare = DevToolsScriptTag.Render("/_bevel", null, new DevToolsSiteInfo(null, "", ""));
        Assert.DoesNotContain("data-site", bare);
        Assert.DoesNotContain("data-path-base", bare);
    }

    [Fact]
    public async Task Injected_tag_carries_the_public_site_origin_and_path_base()
    {
        await using var host = await DevToolsTestHost.StartAsync(o => { o.SiteUrl = "https://example.com/x?y=1"; o.PathBase = "/site"; },
            pipeline: app => app.Use(async (c, next) =>
            {
                if (c.Request.Path.Value == "/t/page") { c.Response.ContentType = "text/html"; await c.Response.WriteAsync("<body>x</body>"); return; }
                await next(c);
            }));
        var r = await host.SendAsync("/t/page", devToolsHeader: false);
        Assert.Contains("data-site-origin=\"https://example.com\"", r.Body);
        Assert.Contains("data-site-path=\"/site\"", r.Body);
        Assert.DoesNotContain("y=1", r.Body);
    }

    [Fact]
    public void Toolbar_js_keeps_page_head_values_local()
    {
        var js = DevToolsAssetsTests.ReadResource("Bevel.DevTools.toolbar.js");
        Assert.Equal(2, js.Split("fetch(").Length - 1); // the API client and the stylesheet only
        Assert.Equal(2, js.Split("localStorage.").Length - 1); // toolbar position state only
        Assert.DoesNotContain("sendBeacon", js);
        Assert.DoesNotContain("XMLHttpRequest", js);
        Assert.DoesNotContain("data-head", js.Replace("\"data-head-tags\"", "").Replace("\"data-head-image\"", "")); // numbers/keywords only
    }
}
