using Bevel.SocialCards.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Bevel.SocialCards.Tests;

public sealed class MyCard : SocialCardComponent
{
    protected override void BuildRenderTree(RenderTreeBuilder b)
    {
        b.AddMarkupContent(0, $"<html><head><style>body{{margin:0;width:1200px;height:630px;background:#224}}</style></head><body dir=\"{Dir}\">");
        b.AddContent(1, Card.Title);
        b.AddMarkupContent(2, $"<i>{Layout.TitleMaxLines}|{Layout.ShowTags}|{Layout.LogoPosition}|{FormatDate(Card.Date)}</i><img src=\"{Asset("cards/logo.svg")}\"></body></html>");
    }
}

public sealed record MyCardData : SocialCardData
{
    public string Badge { get; init; } = "";
}

public sealed class MyCard2 : SocialCardComponent<MyCardData>
{
    protected override bool IncludeBaseStyles => false;

    protected override void BuildRenderTree(RenderTreeBuilder b) => b.AddContent(0, Card.Title + ":" + Card.Badge);
}

public sealed class SocialCardTemplateTests
{
    private static async Task<string> Render<T>(SocialCardData card, SocialCardContext? ctx = null) where T : IComponent
    {
        await using var sp = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var r = new HtmlRenderer(sp, NullLoggerFactory.Instance);
        return await r.Dispatcher.InvokeAsync(async () =>
        {
            RenderFragment fragment = b =>
            {
                b.OpenComponent<CascadingValue<SocialCardContext?>>(0);
                b.AddComponentParameter(1, "Value", ctx);
                b.AddComponentParameter(2, "ChildContent", (RenderFragment)(c =>
                {
                    c.OpenComponent<T>(0);
                    c.AddComponentParameter(1, "Card", card);
                    c.CloseComponent();
                }));
                b.CloseComponent();
            };
            var host = ParameterView.FromDictionary(new Dictionary<string, object?> { ["ChildContent"] = fragment });
            return (await r.RenderComponentAsync<Wrapper>(host)).ToHtmlString();
        });
    }

    private sealed class Wrapper : ComponentBase
    {
        [Parameter] public RenderFragment? ChildContent { get; set; }
        protected override void BuildRenderTree(RenderTreeBuilder b) => b.AddContent(0, ChildContent);
    }

    [Fact]
    public async Task Custom_card_renders_with_fallback_layout_and_dir()
    {
        var html = await Render<MyCard>(new SocialCardData { Title = "Hi", Date = new DateTimeOffset(2026, 3, 4, 0, 0, 0, TimeSpan.Zero), Layout = new SocialCardLayout { ShowTags = false } });
        Assert.Contains("Hi", html);
        Assert.Contains("<i>3|False|TopLeft|Mar 4, 2026</i>", html);
        Assert.Contains("dir=\"auto\"", html);
        Assert.Contains("/_card/assets/cards/logo.svg", html);
    }

    [Fact]
    public async Task Pipeline_context_wins()
    {
        var ctx = new SocialCardContext(SocialCardLayoutMerge.Resolve(new SocialCardLayout { TitleMaxLines = 1 }), "rtl");
        var html = await Render<MyCard>(new SocialCardData { Title = "x" }, ctx);
        Assert.Contains("<i>1|True|TopLeft|</i>", html);
        Assert.Contains("dir=\"rtl\"", html);
    }

    [Fact]
    public async Task Generic_card_exposes_typed_data()
    {
        var html = await Render<MyCard2>(new MyCardData { Title = "T", Badge = "B" });
        Assert.Contains("T:B", html);
    }

    [Fact]
    public async Task Generic_card_rejects_wrong_data_type_with_BEVEL103()
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => Render<MyCard2>(new SocialCardData { Title = "T" }));
        var card = ex as BevelSocialCardException ?? ex.InnerException as BevelSocialCardException;
        Assert.NotNull(card);
        Assert.Equal("BEVEL103", card.Code);
        Assert.Contains("MyCardData", card.Message);
    }

    [Fact]
    public void IncludeBaseStyles_is_readable_and_overridable()
    {
        Assert.True(SocialCardComponent.ReadIncludeBaseStyles(typeof(MyCard)));
        Assert.False(SocialCardComponent.ReadIncludeBaseStyles(typeof(MyCard2)));
    }

    [Fact]
    public async Task Asset_path_appears_in_served_assets()
    {
        var html = await Render<MyCard>(new SocialCardData { Title = "Hi" });
        var assets = new InMemorySocialCardAssetSource().Add("/_card/assets/cards/logo.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><rect width='10' height='10'/></svg>"u8.ToArray());
        var o = await new SocialCardHtmlEngine().RenderAsync(html, assets, new SocialCardViewport(1200, 630), TestContext.Current.CancellationToken);
        var a = Assert.Single(o.ServedAssets, x => x.Url == "/_card/assets/cards/logo.svg");
        Assert.NotNull(a.Sha256);
    }

    [Fact]
    public void Asset_rejects_traversal() =>
        Assert.Throws<ArgumentException>(() => new AssetProbe().Probe("../x"));

    private sealed class AssetProbe : SocialCardComponent
    {
        public string Probe(string p) => Asset(p);
    }

    // ---- registration ----

    [Fact]
    public void UseTemplate_and_AddTemplate_register()
    {
        var o = new BevelSocialCardOptions();
        o.UseTemplate<MyCard>().AddTemplate<MyCard2>("Launch");
        Assert.Equal(typeof(MyCard), o.SiteTemplate);
        Assert.Equal(typeof(MyCard2), o.NamedTemplates["launch"]);
        Assert.Equal(typeof(MyCard2), o.NamedTemplates["LAUNCH"]);
    }

    [Theory]
    [InlineData("launch")]
    [InlineData("LAUNCH")]
    [InlineData("Launch")]
    public void Duplicate_name_any_case_throws_BEVEL105(string second)
    {
        var o = new BevelSocialCardOptions().AddTemplate<MyCard>("launch");
        var ex = Assert.Throws<BevelSocialCardException>(() => o.AddTemplate<MyCard2>(second));
        Assert.Equal("BEVEL105", ex.Code);
        Assert.Contains("BEVEL105", ex.Message);
    }

    [Theory]
    [InlineData("default")]
    [InlineData("DEFAULT")]
    public void Reserved_default_throws_BEVEL105(string name)
    {
        var ex = Assert.Throws<BevelSocialCardException>(() => new BevelSocialCardOptions().AddTemplate<MyCard>(name));
        Assert.Equal("BEVEL105", ex.Code);
        Assert.Contains("reserved", ex.Message);
    }

    [Fact]
    public void Blank_name_throws() =>
        Assert.Throws<BevelSocialCardException>(() => new BevelSocialCardOptions().AddTemplate<MyCard>(" "));

    [Fact]
    public void AddBevelSocialCards_duplicate_surfaces_at_startup()
    {
        var sp = new ServiceCollection()
            .AddBevelSocialCards(o => o.AddTemplate<MyCard>("a").AddTemplate<MyCard2>("A"))
            .BuildServiceProvider();
        Assert.Throws<BevelSocialCardException>(() => sp.GetRequiredService<IOptions<BevelSocialCardOptions>>().Value);
    }

    // ---- options validation ----

    [Fact]
    public void Defaults_are_valid()
    {
        var sp = new ServiceCollection().AddBevelSocialCards().BuildServiceProvider();
        var o = sp.GetRequiredService<IOptions<BevelSocialCardOptions>>().Value;
        Assert.Equal((1200, 630), (o.Width, o.Height));
        Assert.True(o.CacheEnabled);
        Assert.Equal(Math.Min(4, Environment.ProcessorCount), sp.GetRequiredService<SocialCardHtmlEngine>().MaxParallelism);
    }

    [Theory]
    [InlineData(0, 630, null)]
    [InlineData(1200, -1, null)]
    [InlineData(1200, 630, 0)]
    public void Invalid_options_throw_with_code(int w, int h, int? par)
    {
        var sp = new ServiceCollection().AddBevelSocialCards(o => { o.Width = w; o.Height = h; o.MaxParallelism = par; }).BuildServiceProvider();
        var ex = Assert.Throws<OptionsValidationException>(() => sp.GetRequiredService<IOptions<BevelSocialCardOptions>>().Value);
        Assert.Contains("BEVEL105", ex.Message);
    }

    [Fact]
    public void Missing_font_file_is_BEVEL101()
    {
        var sp = new ServiceCollection().AddBevelSocialCards(o => o.Fonts.Add(new SocialCardFont("X", "/nope/x.woff2"))).BuildServiceProvider();
        var ex = Assert.Throws<OptionsValidationException>(() => sp.GetRequiredService<IOptions<BevelSocialCardOptions>>().Value);
        Assert.Contains("BEVEL101", ex.Message);
    }

    [Fact]
    public async Task Replacing_renderer_is_honoured()
    {
        var services = new ServiceCollection().AddBevelSocialCards();
        services.AddSingleton<ISocialCardRenderer, FixedRenderer>();
        var sp = services.BuildServiceProvider();
        var r = await sp.GetRequiredService<ISocialCardRenderer>().RenderAsync(
            new SocialCardRequest("/cards/x.png", new SocialCardData(), new SocialCardOptionsSnapshot(1, 1, null, SocialCardLayoutMerge.Resolve(), "auto", null, null, []), sp), TestContext.Current.CancellationToken);
        Assert.Equal(new byte[] { 1 }, r.Png.ToArray());
    }

    private sealed class FixedRenderer : ISocialCardRenderer
    {
        public ValueTask<SocialCardResult> RenderAsync(SocialCardRequest request, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new SocialCardResult(new byte[] { 1 }));
    }
}
