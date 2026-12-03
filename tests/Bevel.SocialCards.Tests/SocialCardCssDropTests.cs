using Bevel.SocialCards.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.SocialCards.Tests;

public sealed class SocialCardCssDropTests
{
    private static async Task<IReadOnlyList<string>> Warnings(params (string label, string css)[] sheets)
    {
        var styles = string.Concat(sheets.Select(s => $"<style data-card=\"{s.label}\">{s.css}</style>"));
        var html = $"<!DOCTYPE html><html><head>{styles}</head><body><div class=x>hi</div></body></html>";
        var o = await new SocialCardHtmlEngine().RenderAsync(html, new InMemorySocialCardAssetSource(), new SocialCardViewport(200, 100), TestContext.Current.CancellationToken);
        return o.CssWarnings ?? [];
    }

    [Fact]
    public async Task Valid_css_including_shorthands_custom_properties_and_data_urls_warns_nothing()
    {
        var w = await Warnings(("ok", """
            /* comment: x */
            :root { --a: 1; --card-bg-image: url("data:image/png;base64,AAAA"); }
            .x { background: repeating-linear-gradient(45deg, #000, #fff 10px); margin: 0 auto; font: 12px/1.2 sans-serif; }
            @media (min-width: 10px) { .x { color: red } }
            @font-face { font-family: T; src: url(/x.woff2) format("woff2"); }
            """));
        Assert.Empty(w);
    }

    [Fact]
    public async Task Vendor_prefixed_and_unknown_declarations_are_never_flagged()
    {
        var w = await Warnings(("v", ".x{display:-webkit-box;-webkit-line-clamp:3;-webkit-box-orient:vertical;line-clamp:3;definitely-not-css:1}"));
        Assert.Empty(w);
    }

    [Fact]
    public async Task A_sheet_that_parses_to_nothing_is_reported_as_ignored()
    {
        var w = await Warnings(("broken.css", "@@@ { }}} {{"));
        Assert.Contains(w, m => m.Contains("'broken.css'"));
    }

    [Fact]
    public async Task Package_base_css_and_every_bundled_style_parse_without_drops()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Bevel.SocialCards", "Assets", "styles");
        var styles = Directory.GetDirectories(root).Select(Path.GetFileName).ToArray();
        Assert.NotEmpty(styles);
        var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var src = new CompositeSocialCardAssetSource(new InMemorySocialCardAssetSource(), EmbeddedSocialCardAssetSource.Instance);
        foreach (var style in styles)
        {
            var snap = new SocialCardOptionsSnapshot(1200, 630, null, SocialCardLayoutMerge.Resolve(new SocialCardLayout()), "auto", style, null, []);
            var html = await SocialCardDocumentBuilder.BuildAsync(new SocialCardData { Title = "T" }, snap, [], src, services, TestContext.Current.CancellationToken);
            var o = await new SocialCardHtmlEngine().RenderAsync(html, src, new SocialCardViewport(1200, 630), TestContext.Current.CancellationToken);
            Assert.True((o.CssWarnings ?? []).Count == 0, $"{style}: {string.Join("; ", o.CssWarnings ?? [])}");
        }
    }

    [Fact]
    public async Task Docs_hero_and_item_template_stylesheets_are_not_flagged()
    {
        var repo = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var files = new[] { Path.Combine(repo, "docs", "Bevel.Docs", "wwwroot", "cards", "hero.css") }
            .Concat(Directory.GetFiles(Path.Combine(repo, "src", "Bevel.Templates"), "*.css", SearchOption.AllDirectories)
                .Where(f => !f.Contains("/obj/") && !f.Contains("/bin/"))).ToArray();
        Assert.NotEmpty(files);
        var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        foreach (var file in files)
        {
            var mem = new InMemorySocialCardAssetSource().Add("/_card/assets/extra.css", await File.ReadAllBytesAsync(file, TestContext.Current.CancellationToken));
            var src = new CompositeSocialCardAssetSource(mem, EmbeddedSocialCardAssetSource.Instance);
            var snap = new SocialCardOptionsSnapshot(1200, 630, null, SocialCardLayoutMerge.Resolve(new SocialCardLayout()), "auto", null, null, ["extra.css"]);
            var html = await SocialCardDocumentBuilder.BuildAsync(new SocialCardData { Title = "T" }, snap, [], src, services, TestContext.Current.CancellationToken);
            var o = await new SocialCardHtmlEngine().RenderAsync(html, src, new SocialCardViewport(1200, 630), TestContext.Current.CancellationToken);
            Assert.True((o.CssWarnings ?? []).Count == 0, $"{file}: {string.Join("; ", o.CssWarnings ?? [])}");
        }
    }
}
