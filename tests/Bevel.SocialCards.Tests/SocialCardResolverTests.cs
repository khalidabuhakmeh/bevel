using Bevel.SocialCards.Internal;

namespace Bevel.SocialCards.Tests;

public sealed class LaunchCard : SocialCardComponent
{
    protected override bool IncludeBaseStyles => false;

    protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder b) =>
        b.AddMarkupContent(0, $"<div style=\"width:1200px;height:630px;background:#c00;color:#fff;font-size:60px\">launch {System.Net.WebUtility.HtmlEncode(Card.Title)}</div>");
}

public sealed class HeroCard : SocialCardComponent
{
    protected override bool IncludeBaseStyles => false;

    protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder b) =>
        b.AddMarkupContent(0, $"<div style=\"width:1200px;height:630px;background:#06c;color:#fff;font-size:60px\">hero {System.Net.WebUtility.HtmlEncode(Card.Title)}</div>");
}

public sealed class SiteCard : SocialCardComponent
{
    protected override bool IncludeBaseStyles => false;

    protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder b) =>
        b.AddMarkupContent(0, $"<div style=\"width:1200px;height:630px;background:#060;color:#fff;font-size:60px\">site {System.Net.WebUtility.HtmlEncode(Card.Title)}</div>");
}

public sealed class SocialCardResolverTests
{
    private static SocialCardData Card(Func<SocialCardData, SocialCardData>? f = null) => (f ?? (c => c))(new SocialCardData { Title = "T" });

    private static BevelSocialCardOptions Site(Action<BevelSocialCardOptions>? f = null)
    {
        var o = new BevelSocialCardOptions();
        f?.Invoke(o);
        return o;
    }

    private static SocialCardResolved Resolve(SocialCardData card, SocialCardMappingConfig? m = null, BevelSocialCardOptions? o = null) =>
        SocialCardResolver.Resolve("/cards/x.png", card, m, o ?? Site());

    private sealed record Member(
        string Name,
        string A,
        string B,
        Func<SocialCardData, string, SocialCardData> OnCard,
        Action<SocialCardMappingConfig, string> OnMapping,
        Action<BevelSocialCardOptions, string> OnSite,
        Func<SocialCardResolved, string?> Read,
        string? BuiltIn)
    {
        public override string ToString() => Name;
    }

    public static TheoryData<string> MemberNames() => new() { "Style", "Background", "SiteName", "Dir" };

    private static Member MemberByName(string name) => AllMembers().First(m => m.Name == name);

    private static Member[] AllMembers() =>
    [
        new Member("Style", "gradient", "mesh", (c, v) => c with { Style = v }, (m, v) => m.Style = v, (o, v) => o.Style = v, r => r.Snapshot.Style, null),
        new Member("Background", "a.png", "b.png", (c, v) => c with { Background = v }, (m, v) => m.Background = v, (o, v) => o.Background = v, r => r.Snapshot.Background, null),
        new Member("SiteName", "Card Site", "Other Site", (c, v) => c with { SiteName = v }, (m, v) => m.Defaults = new SocialCardData { SiteName = v }, (o, v) => o.SiteName = v, r => r.Card.SiteName, null),
        new Member("Dir", "rtl", "ltr", (c, v) => c with { Dir = v }, (m, v) => m.Defaults = new SocialCardData { Dir = v }, (o, v) => o.Defaults = new SocialCardData { Dir = v }, r => r.Snapshot.Dir, "auto"),
    ];

    [Theory]
    [MemberData(nameof(MemberNames))]
    public void Card_beats_mapping_beats_site_beats_builtin(string member)
    {
        var m = MemberByName(member);
        // card beats mapping and site
        var map1 = new SocialCardMappingConfig();
        m.OnMapping(map1, m.B);
        Assert.Equal(m.A, m.Read(Resolve(m.OnCard(Card(), m.A), map1, Site(o => m.OnSite(o, m.B)))));

        // mapping beats site
        var map2 = new SocialCardMappingConfig();
        m.OnMapping(map2, m.A);
        Assert.Equal(m.A, m.Read(Resolve(Card(), map2, Site(o => m.OnSite(o, m.B)))));

        // site beats built-in
        Assert.Equal(m.A, m.Read(Resolve(Card(), null, Site(o => m.OnSite(o, m.A)))));

        // nothing set: built-in
        Assert.Equal(m.BuiltIn, m.Read(Resolve(Card())));
    }

    [Fact]
    public void Explicit_mapping_calls_beat_mapping_defaults_and_site_explicit_beats_site_defaults()
    {
        var map = new SocialCardMappingConfig { Style = "mesh", Defaults = new SocialCardData { Style = "gradient" } };
        Assert.Equal("mesh", Resolve(Card(), map).Snapshot.Style);
        var site = Site(o => { o.Style = "blueprint"; o.Defaults = new SocialCardData { Style = "geometric" }; });
        Assert.Equal("blueprint", Resolve(Card(), null, site).Snapshot.Style);
    }

    [Fact]
    public void Layout_merges_per_member_across_levels()
    {
        var card = Card(c => c with { Layout = new SocialCardLayout { ShowTags = false } });
        var map = new SocialCardMappingConfig
        {
            Defaults = new SocialCardData { Layout = new SocialCardLayout { TitleMaxLines = 2, ShowTags = true } },
        };
        var site = Site(o => o.Defaults = new SocialCardData
        {
            Layout = new SocialCardLayout { LogoPosition = SocialCardLogoPosition.TopRight, TitleMaxLines = 1, ShowDate = false },
        });

        var l = Resolve(card, map, site).Snapshot.Layout;
        Assert.False(l.ShowTags); // card
        Assert.Equal(2, l.TitleMaxLines); // mapping beats site
        Assert.Equal(SocialCardLogoPosition.TopRight, l.LogoPosition); // site
        Assert.False(l.ShowDate); // site
        Assert.True(l.ShowFooter); // built-in
        Assert.Equal(2, l.DescriptionMaxLines); // built-in
    }

    [Fact]
    public void Card_layout_changes_only_the_member_it_sets()
    {
        var l = Resolve(Card(c => c with { Layout = new SocialCardLayout { ShowTags = false } })).Snapshot.Layout;
        Assert.Equal(SocialCardLayoutMerge.Resolve() with { ShowTags = false }, l);
    }

    [Fact]
    public void Stylesheets_append_site_then_mapping_then_card()
    {
        var site = Site(o => { o.Stylesheets.Add("site1.css"); o.Stylesheets.Add("site2.css"); });
        var map = new SocialCardMappingConfig();
        map.AddStylesheet("map1.css");
        map.AddStylesheet("map2.css");
        var card = Card(c => c with { Stylesheets = ["card1.css"] });
        Assert.Equal(["site1.css", "site2.css", "map1.css", "map2.css", "card1.css"], Resolve(card, map, site).Snapshot.Stylesheets);
    }

    [Fact]
    public void Template_precedence_card_name_then_mapping_type_then_site_then_builtin()
    {
        var site = Site(o => { o.UseTemplate<SiteCard>(); o.AddTemplate<LaunchCard>("launch"); });
        var map = new SocialCardMappingConfig { Template = typeof(HeroCard) };

        Assert.Equal(typeof(LaunchCard), Resolve(Card(c => c with { Template = "LAUNCH" }), map, site).Snapshot.TemplateType); // card beats mapping
        Assert.Equal(typeof(HeroCard), Resolve(Card(), map, site).Snapshot.TemplateType); // mapping beats site
        Assert.Equal(typeof(SiteCard), Resolve(Card(), null, site).Snapshot.TemplateType); // site
        Assert.Null(Resolve(Card()).Snapshot.TemplateType); // built-in
        Assert.Equal(typeof(SiteCard), Resolve(Card(c => c with { Template = "default" }), map, site).Snapshot.TemplateType); // reserved name = site template
    }

    [Fact]
    public void Mapping_template_applies_only_to_that_mapping()
    {
        var a = new SocialCardMappingConfig { Template = typeof(HeroCard) };
        var b = new SocialCardMappingConfig();
        Assert.Equal(typeof(HeroCard), Resolve(Card(), a).Snapshot.TemplateType);
        Assert.Null(Resolve(Card(), b).Snapshot.TemplateType);
    }

    [Fact]
    public void Unknown_template_name_is_BEVEL107_and_lists_registered_names()
    {
        var site = Site(o => { o.AddTemplate<LaunchCard>("launch"); o.AddTemplate<HeroCard>("hero"); });
        var ex = Assert.Throws<BevelSocialCardException>(() => Resolve(Card(c => c with { Template = "lanuch" }), null, site));
        Assert.Equal("BEVEL107", ex.Code);
        Assert.Contains("/cards/x.png", ex.Message);
        Assert.Contains("'lanuch'", ex.Message);
        Assert.Contains("'hero', 'launch'", ex.Message);
    }

    [Fact]
    public void Title_and_tags_are_never_defaulted_and_blank_title_is_BEVEL103()
    {
        var site = Site(o => o.Defaults = new SocialCardData { Title = "Site title", Tags = ["x"], Description = "d" });
        var r = Resolve(Card(), null, site);
        Assert.Equal("T", r.Card.Title);
        Assert.Empty(r.Card.Tags);
        Assert.Null(r.Card.Description);

        var ex = Assert.Throws<BevelSocialCardException>(() => Resolve(new SocialCardData { Title = "  " }, null, site));
        Assert.Equal("BEVEL103", ex.Code);
    }

    [Fact]
    public void Derived_data_type_is_preserved()
    {
        var r = Resolve(new MyCardData { Title = "T", Badge = "b" });
        var d = Assert.IsType<MyCardData>(r.Card);
        Assert.Equal("b", d.Badge);
    }
}
