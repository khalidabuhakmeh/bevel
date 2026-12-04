using System.Text.Json;
using Xunit;

namespace Bevel.Tests.DevTools;

public sealed class DevToolsImageAndItemTests
{
    private static DevToolsPanelResult San(params DevToolsBlock[] blocks) =>
        DevToolsResultSanitizer.Sanitize(new DevToolsPanelResult { Blocks = blocks });

    [Theory]
    [InlineData("https://evil.example/x.png")]
    [InlineData("http://evil.example/x.png")]
    [InlineData("//evil.example/x.png")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:image/png;base64,AAAA")]
    [InlineData("/a/../b.png")]
    [InlineData("og/x.png")]
    [InlineData("")]
    public void Image_with_a_non_site_relative_src_is_dropped(string src)
    {
        Assert.Empty(San(new DevToolsImageBlock(src, "alt")).Blocks);
        Assert.Empty(San(new DevToolsImageGridBlock([new DevToolsImage(src, "alt")])).Blocks.OfType<DevToolsImageGridBlock>().SelectMany(g => g.Images));
    }

    [Fact]
    public void Image_keeps_a_site_relative_src_and_clamps_dimensions()
    {
        var b = Assert.IsType<DevToolsImageBlock>(San(new DevToolsImageBlock("/og/a.png?x=1#f", "a\nb", 1200, -5, "c\n")).Blocks.Single());
        Assert.Equal("/og/a.png", b.Src);
        Assert.Equal(1200, b.Width);
        Assert.Null(b.Height);
        Assert.DoesNotContain('\n', b.Alt + b.Caption);
    }

    [Fact]
    public void Image_and_item_list_json_shape()
    {
        var json = JsonSerializer.Serialize(San(
            new DevToolsImageBlock("/og/a.png", "alt", 1200, 630, "cap"),
            new DevToolsImageGridBlock([new DevToolsImage("/og/b.png", "b")]),
            new DevToolsItemListBlock([
                new DevToolsItem("dateModified", new DevToolsBadge("warning", DevToolsTone.Warning), "BEVEL121",
                    "Missing recommended property.", "Article · #article", new DevToolsLink("Guide", "https://developers.google.com/x?y=1")),
                new DevToolsItem("t", Link: new DevToolsLink("bad", "javascript:alert(1)"))])), DevToolsJson.Options);
        using var doc = JsonDocument.Parse(json);
        var blocks = doc.RootElement.GetProperty("blocks");
        Assert.Equal("image", blocks[0].GetProperty("kind").GetString());
        Assert.Equal("/og/a.png", blocks[0].GetProperty("src").GetString());
        Assert.Equal(630, blocks[0].GetProperty("height").GetInt32());
        Assert.Equal("imageGrid", blocks[1].GetProperty("kind").GetString());
        Assert.Equal("/og/b.png", blocks[1].GetProperty("images")[0].GetProperty("src").GetString());
        var items = blocks[2].GetProperty("items");
        Assert.Equal("itemList", blocks[2].GetProperty("kind").GetString());
        Assert.Equal("warning", items[0].GetProperty("badge").GetProperty("tone").GetString());
        Assert.Equal("BEVEL121", items[0].GetProperty("code").GetString());
        Assert.Equal("https://developers.google.com/x", items[0].GetProperty("link").GetProperty("href").GetString());
        Assert.Equal(JsonValueKind.Null, items[1].GetProperty("link").ValueKind); // javascript: dropped
        Assert.DoesNotContain("javascript:", json);
        Assert.DoesNotContain("y=1", json);
    }

    [Fact]
    public async Task Item_reaches_the_panel_but_is_never_serialized_or_rendered()
    {
        object? seen = null;
        var panel = new LambdaPanel("test.item", DevToolsPanelScope.Both, 0, (ctx, _) =>
        {
            seen = ctx.Item;
            return ValueTask.FromResult(DevToolsPanelResult.Ok("item " + (ctx.Item is null ? "none" : "present")));
        });
        await using var host = await DevToolsTestHost.StartAsync(panels: [panel]);
        var api = await host.SendAsync("/_bevel/api/v1/page?path=/posts/first");
        var view = await host.SendAsync("/_bevel/routes?path=/posts/first");
        var article = Assert.IsType<TestBlogArticle>(seen);
        Assert.Equal("first", article.Slug);
        Assert.Contains("item present", api.Body);
        foreach (var body in new[] { api.Body, view.Body })
        {
            Assert.DoesNotContain(article.Body, body); // sentinel: "Body of first article"
            Assert.DoesNotContain(article.Title, body);
        }

        // A site-wide request has no item.
        seen = new object();
        await host.SendAsync("/_bevel/api/v1/site");
        Assert.Null(seen);
    }

    [Fact]
    public void Route_summary_carries_no_item()
    {
        Assert.DoesNotContain(typeof(DevToolsRouteSummary).GetProperties(), p => p.Name == "Item");
    }

    [Theory]
    [InlineData("https://example.com/" + "a/very/long/path/segment/")]
    public void Ellipsis_is_not_percent_encoded_when_truncated_text_is_sanitized_again(string prefix)
    {
        var once = DevToolsText.Safe(prefix + new string('x', 400), 60);
        Assert.EndsWith("…", once);
        var twice = DevToolsText.Safe(once, 300);
        Assert.EndsWith("…", twice);
        Assert.DoesNotContain("%E2%80%A6", twice, StringComparison.OrdinalIgnoreCase);
        // and through the result sanitizer (table cell, key/value, item list)
        var r = DevToolsResultSanitizer.Sanitize(new DevToolsPanelResult
        {
            Blocks = [new DevToolsTableBlock(["c"], [[DevToolsCell.Plain(once)]]), new DevToolsKeyValueBlock([new("l", once)])]
        });
        Assert.DoesNotContain("%E2%80%A6", JsonSerializer.Serialize(r, DevToolsJson.Options), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Ellipsis_follows_an_encoded_url_when_a_long_value_is_truncated()
    {
        var s = DevToolsText.Safe("see https://example.com/" + new string('a', 200), 40);
        Assert.EndsWith("…", s);
        Assert.DoesNotContain("%E2", s);
    }

    [Fact]
    public async Task Bevel_page_renders_lazy_image_buttons_and_item_lists_without_hostile_sources()
    {
        var panel = new LambdaPanel("test.img", DevToolsPanelScope.Both, 0, (_, _) => ValueTask.FromResult(new DevToolsPanelResult
        {
            Blocks =
            [
                new DevToolsImageBlock("/og/a.png", "A <b>card</b>", 1200, 630),
                new DevToolsImageBlock("https://evil.example/x.png", "evil"),
                new DevToolsImageBlock("javascript:alert(1)", "js"),
                new DevToolsItemListBlock([new DevToolsItem("prop", new DevToolsBadge("warning", DevToolsTone.Warning), "C1", "short", "Article · #a",
                    new DevToolsLink("Guide", "https://example.com/g"))])
            ]
        }));
        await using var host = await DevToolsTestHost.StartAsync(panels: [panel]);
        var body = (await host.SendAsync("/_bevel", devToolsHeader: false)).Body;
        Assert.Contains("class=\"bv-img\"", body);
        Assert.Contains("target=\"_blank\"", body);
        Assert.DoesNotContain("data-bevel-image", body);
        Assert.Contains("loading=\"lazy\"", body);
        Assert.Contains("src=\"/og/a.png\"", body);
        Assert.DoesNotContain("evil.example", body);
        Assert.DoesNotContain("javascript:", body);
        Assert.DoesNotContain("<b>card", body);
        Assert.Contains("bv-item-title", body);
        Assert.Contains("rel=\"noopener noreferrer\"", body);
        Assert.DoesNotContain("<script>", body);
    }
}
