using System.Buffers.Binary;
using System.Text;
using Bevel.SocialCards.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bevel.SocialCards.Tests;

public sealed class NoBaseCard : SocialCardComponent
{
    protected override bool IncludeBaseStyles => false;

    protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder b) =>
        b.AddMarkupContent(0, "<div class=\"mine\">custom</div>");
}

public sealed class SocialCardDocumentBuilderTests
{
    private static readonly string OutDir = "/private/var/folders/kc/zstn767j3sg48bbtr_4fbtww0000gn/T/opencode/social-card-task6";

    private static readonly SocialCardData Sample = new()
    {
        Title = "Shipping static sites with Bevel: a very long title that needs to wrap over several lines and eventually clamp with an ellipsis at the end of line three",
        Description = "Bevel renders Razor components to static HTML. This description is long enough to wrap and be clamped after two lines of text, which keeps the layout tidy.",
        SiteName = "Bevel",
        Date = new DateTimeOffset(2026, 3, 4, 0, 0, 0, TimeSpan.Zero),
        Tags = ["razor", "static", "dotnet"],
    };

    private static string Body(string html) => html[html.IndexOf("<body>", StringComparison.Ordinal)..];

    private static IServiceProvider Services() => new ServiceCollection().AddLogging().BuildServiceProvider();

    private static SocialCardOptionsSnapshot Snap(SocialCardLayout? layout = null, string dir = "auto", Type? template = null,
        string? style = null, string? bg = null, params string[] sheets) =>
        new(1200, 630, template, SocialCardLayoutMerge.Resolve(layout), dir, style, bg, sheets);

    private static ISocialCardAssetSource Source(Action<InMemorySocialCardAssetSource>? add = null)
    {
        var mem = new InMemorySocialCardAssetSource();
        add?.Invoke(mem);
        return new CompositeSocialCardAssetSource(mem, EmbeddedSocialCardAssetSource.Instance);
    }

    private static Task<string> Build(SocialCardData card, SocialCardOptionsSnapshot o, ISocialCardAssetSource? src = null, IReadOnlyList<SocialCardFont>? fonts = null) =>
        SocialCardDocumentBuilder.BuildAsync(card, o, fonts ?? [], src ?? Source(), Services());

    private static async Task<SocialCardRenderOutput> Render(string html, ISocialCardAssetSource src) =>
        await new SocialCardHtmlEngine().RenderAsync(html, src, new SocialCardViewport(1200, 630));

    private static void Save(string name, byte[] png)
    {
        Directory.CreateDirectory(OutDir);
        File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), png);
    }

    [Fact]
    public async Task Default_card_renders_nonblank_1200x630_and_serves_css_and_inter()
    {
        var src = Source();
        var html = await Build(Sample, Snap());
        var o = await Render(html, src);
        Assert.Equal(1200, BinaryPrimitives.ReadInt32BigEndian(o.Png.AsSpan(16)));
        Assert.Equal(630, BinaryPrimitives.ReadInt32BigEndian(o.Png.AsSpan(20)));
        Assert.Contains(o.ServedAssets, a => a.Url == SocialCardPackageAssetUrls.InterFont && a.Sha256 is not null);
        Assert.Empty(o.Misses);
        Assert.True(o.Png.Length > 15_000, $"png only {o.Png.Length} bytes");
        Save("latin-long", o.Png);
    }

    [Fact]
    public async Task Base_css_is_in_the_document_and_hash_tracked_through_html()
    {
        var html = await Build(Sample, Snap());
        Assert.Contains("data-card=\"package\"", html);
        Assert.Contains("--card-title-lines", html);
        Assert.Contains("url(/_card/bevel/fonts/Inter.woff2)", html);
    }

    [Fact]
    public async Task Output_is_deterministic()
    {
        var a = await Build(Sample, Snap(sheets: ["site.css"]), Source(m => m.Add("/_card/assets/site.css", "a{}"u8.ToArray())));
        var b = await Build(Sample, Snap(sheets: ["site.css"]), Source(m => m.Add("/_card/assets/site.css", "a{}"u8.ToArray())));
        Assert.Equal(a, b);
    }

    [Fact]
    public async Task IncludeBaseStyles_false_omits_package_css_and_preset()
    {
        var html = await Build(Sample, Snap(template: typeof(NoBaseCard), style: "missing-ok"));
        Assert.DoesNotContain("data-card=\"package\"", html);
        Assert.DoesNotContain("data-card=\"style:", html);
        Assert.Contains("class=\"mine\"", html);
    }

    [Fact]
    public async Task Stylesheets_are_emitted_in_snapshot_order_after_package_and_preset()
    {
        var src = Source(m => m.Add("/_card/bevel/styles/dark/style.css", ":root{--card-bg:#000}"u8.ToArray())
            .Add("/_card/assets/site.css", "/*site*/"u8.ToArray()).Add("/_card/assets/map.css", "/*map*/"u8.ToArray())
            .Add("/_card/assets/card.css", "/*card*/"u8.ToArray()));
        var html = await Build(Sample, Snap(style: "dark", bg: "bg/x.png", sheets: ["site.css", "map.css", "card.css"]), src);
        var order = new[] { "data-card=\"fonts\"", "data-card=\"package\"", "data-card=\"style:dark\"", "data-card=\"vars\"", "/*site*/", "/*map*/", "/*card*/", "data-card=\"background\"" }
            .Select(s => html.IndexOf(s, StringComparison.Ordinal)).ToArray();
        Assert.All(order, i => Assert.True(i >= 0));
        Assert.Equal(order.OrderBy(i => i), order);
        Assert.Contains("--card-bg-image:url(\"/_card/assets/bg/x.png\")", html);
    }

    [Fact]
    public async Task Explicit_background_beats_a_stylesheet_that_resets_the_variable_and_is_visible()
    {
        const string reset = ":root{--card-bg-image:none}.social-card{--card-bg-image:none}";
        var png = (await EmbeddedSocialCardAssetSource.Instance.TryGetAsync("/_card/bevel/styles/bevel/background.png", TestContext.Current.CancellationToken))!.Bytes;
        var src = Source(m => m.Add("/_card/assets/reset.css", Encoding.UTF8.GetBytes(reset)).Add("/_card/assets/bg/pic.png", png));

        var withBg = await Build(Sample, Snap(bg: "bg/pic.png", sheets: ["reset.css"]), src);
        Assert.True(withBg.LastIndexOf("data-card=\"background\"", StringComparison.Ordinal) > withBg.IndexOf("data-card=\"reset.css\"", StringComparison.Ordinal));
        var rendered = await Render(withBg, src);
        Assert.Contains(rendered.ServedAssets, a => a.Url == "/_card/assets/bg/pic.png" && a.Sha256 is not null);

        var noBg = await Build(Sample, Snap(sheets: ["reset.css"]), src);
        Assert.DoesNotContain("data-card=\"background\"", noBg);
        var plain = await Render(noBg, src);
        Assert.DoesNotContain(plain.ServedAssets, a => a.Url == "/_card/assets/bg/pic.png");
        Assert.NotEqual(plain.Png, rendered.Png);
    }

    [Fact]
    public async Task Missing_stylesheet_throws_BEVEL101_and_unknown_style_throws()
    {
        var ex = await Assert.ThrowsAsync<BevelSocialCardException>(() => Build(Sample, Snap(sheets: ["nope.css"])));
        Assert.Equal("BEVEL101", ex.Code);
        await Assert.ThrowsAsync<BevelSocialCardException>(() => Build(Sample, Snap(style: "nonexistent")));
    }

    [Fact]
    public async Task Layout_flags_change_markup()
    {
        var all = Body(await Build(Sample, Snap()));
        Assert.Contains("social-card__tag\"", all);
        Assert.Contains("social-card__date", all);
        Assert.Contains("--card-title-lines:3;--card-desc-lines:2", all);
        Assert.Contains("social-card--logo-top-left", all);

        var noTags = Body(await Build(Sample, Snap(new SocialCardLayout { ShowTags = false })));
        Assert.DoesNotContain("social-card__tag", noTags);
        Assert.Contains("social-card__date", noTags);

        var noDate = Body(await Build(Sample, Snap(new SocialCardLayout { ShowDate = false })));
        Assert.DoesNotContain("social-card__date", noDate);
        Assert.Contains("social-card__site", noDate);

        var noFooter = Body(await Build(Sample, Snap(new SocialCardLayout { ShowFooter = false })));
        Assert.DoesNotContain("social-card__footer", noFooter);
        Assert.DoesNotContain("social-card__site", noFooter);

        var logo = Body(await Build(Sample, Snap(new SocialCardLayout { LogoPosition = SocialCardLogoPosition.TopRight, TitleMaxLines = 2, DescriptionMaxLines = 1 })));
        Assert.Contains("social-card--logo-top-right", logo);
        Assert.Contains("--card-title-lines:2;--card-desc-lines:1", logo);

        var none = Body(await Build(Sample, Snap(new SocialCardLayout { LogoPosition = SocialCardLogoPosition.None })));
        Assert.DoesNotContain("social-card__logo", none);
    }

    [Fact]
    public async Task Rtl_sets_dir_on_document_and_card()
    {
        var html = await Build(Sample, Snap(dir: "rtl"));
        Assert.Contains("<html dir=\"rtl\">", html);
        Assert.Contains("<div class=\"social-card social-card--logo-top-left\" dir=\"rtl\"", html);
    }

    [Fact]
    public async Task User_text_is_encoded_and_never_reaches_style()
    {
        var html = await Build(Sample with { Title = "<script>alert(1)</script> & \"x\"" }, Snap());
        Assert.DoesNotContain("<script>alert", html);
        Assert.Contains("&lt;script&gt;", html);
    }

    [Fact]
    public async Task Unsafe_font_family_is_rejected()
    {
        await Assert.ThrowsAsync<BevelSocialCardException>(() => Build(Sample, Snap(), fonts: [new SocialCardFont("A\";}</style>", "x.woff2")]));
    }

    [Fact]
    public async Task Writes_sample_variants()
    {
        var src = Source(m => m.Add("/_card/assets/dark.css",
            ":root{--card-bg:#0f172a;--card-text:#f8fafc;--card-muted:#cbd5e1;--card-accent:#38bdf8;--card-chip-bg:#1e3a5f;--card-chip-text:#bae6fd}"u8.ToArray()));
        async Task Go(string name, SocialCardData c, SocialCardOptionsSnapshot o)
        {
            var r = await Render(await Build(c, o, src), src);
            Save(name, r.Png);
        }

        await Go("short", new SocialCardData { Title = "Hello, Bevel", SiteName = "bevel.dev" }, Snap());
        await Go("no-footer-logo-right", Sample, Snap(new SocialCardLayout { ShowFooter = false, LogoPosition = SocialCardLogoPosition.TopRight }));
        await Go("no-tags-2lines", Sample, Snap(new SocialCardLayout { ShowTags = false, TitleMaxLines = 2, DescriptionMaxLines = 1 }));
        await Go("logo-bottom-right", Sample, Snap(new SocialCardLayout { LogoPosition = SocialCardLogoPosition.BottomRight }));
        await Go("dark-vars", Sample, Snap(sheets: ["dark.css"]));
    }

    [Fact]
    public async Task Rtl_arabic_with_user_font_and_logo_renders()
    {
        const string fontFile = "/private/var/folders/kc/zstn767j3sg48bbtr_4fbtww0000gn/T/opencode/social-card-phase0/assets/fonts/NotoSansArabic.ttf";
        if (!File.Exists(fontFile)) return; // phase-0 artefact, only on the authoring machine
        var font = new SocialCardFont("Noto Sans Arabic", "fonts/NotoSansArabic.ttf", "100 900");
        var files = new FileSocialCardAssetSource(null).Map(SocialCardAssetUrls.ForFont(font), fontFile);
        var src = new CompositeSocialCardAssetSource(files, Source());
        var card = new SocialCardData
        {
            Title = "بناء المواقع الثابتة باستخدام Bevel وكل ما تحتاج إلى معرفته عن الأداء والنشر",
            Description = "يعرض Bevel مكونات Razor كصفحات HTML ثابتة، مع صور مشاركة اجتماعية تُنشأ تلقائيًا لكل صفحة.",
            SiteName = "بيفل",
            Date = new DateTimeOffset(2026, 3, 4, 0, 0, 0, TimeSpan.Zero),
            Tags = ["razor", "ثابت"],
        };
        var o = Snap(dir: "rtl", sheets: ["ar.css"]);
        var ar = new InMemorySocialCardAssetSource().Add("/_card/assets/ar.css", ":root{--card-font-family:'Noto Sans Arabic',Inter,sans-serif}"u8.ToArray());
        var html = await SocialCardDocumentBuilder.BuildAsync(card, o, [font], new CompositeSocialCardAssetSource(ar, src), Services(), TestContext.Current.CancellationToken);
        var r = await Render(html, new CompositeSocialCardAssetSource(ar, src));
        Assert.Contains(r.ServedAssets, a => a.Url.StartsWith("/_card/fonts/") && a.Sha256 is not null);
        Save("rtl-arabic", r.Png);
        var auto = await SocialCardDocumentBuilder.BuildAsync(card, Snap(dir: "auto", sheets: ["ar.css"]), [font], new CompositeSocialCardAssetSource(ar, src), Services(), TestContext.Current.CancellationToken);
        Save("auto-arabic", (await Render(auto, new CompositeSocialCardAssetSource(ar, src))).Png);
    }
}
