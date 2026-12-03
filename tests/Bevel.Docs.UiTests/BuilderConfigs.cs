namespace Bevel.Docs.UiTests;

/// <summary>One builder configuration used by the emit/render and fidelity tests (driven through the share hash).</summary>
/// <param name="Id">Identifier: lowercase letters, digits and underscores (it becomes a C# namespace in the fixture project).</param>
/// <param name="Settings">Builder settings (the share-hash JSON shape).</param>
/// <param name="Fidelity">Which fidelity thresholds apply.</param>
public sealed record BuilderConfig(string Id, object Settings, FidelityClass Fidelity = FidelityClass.Latin);

public enum FidelityClass
{
    /// <summary>Latin or Arabic text with bundled/standard fonts: the tight thresholds.</summary>
    Latin,

    /// <summary>CJK, emoji and extreme configs: browser and engine shape text differently, so the global thresholds apply.</summary>
    Global,
}

public static class BuilderConfigs
{
    public static readonly string[] Styles = ["minimal-light", "minimal-dark", "gradient", "mesh", "blueprint", "geometric", "bevel"];

    private const string ArabicTitle = "نشر المواقع الثابتة باستخدام ASP.NET Core";
    private const string ArabicDescription = "يحوّل Bevel مكوّنات Razor وملفات Markdown إلى مواقع سريعة جاهزة للنشر.";

    public static IReadOnlyList<BuilderConfig> All { get; } = Build();

    public static IEnumerable<TheoryDataRow<string>> Ids => All.Select(c => new TheoryDataRow<string>(c.Id));

    public static BuilderConfig Get(string id) => All.Single(c => c.Id == id);

    private static List<BuilderConfig> Build()
    {
        var list = Styles.Select(s => new BuilderConfig("style_" + s.Replace('-', '_'), new { style = s })).ToList();
        list.AddRange(
        [
            new("arabic_rtl", new
            {
                font = "noto-sans-arabic",
                data = new { title = ArabicTitle, description = ArabicDescription, dir = "rtl", tags = new[] { "دليل", "بطاقات" } },
            }),
            new("japanese", new
            {
                font = "noto-sans-jp",
                data = new { title = "ASP.NET Core で静的サイトを公開する", description = "Bevel は Razor コンポーネントと Markdown から、高速な静的サイトを作ります。", tags = new[] { "ガイド", "ソーシャルカード" } },
            }, FidelityClass.Global),
            new("emoji", new
            {
                font = "twemoji",
                data = new { title = "Launch day 🚀 ship it 👍", description = "Color emoji need an emoji font such as Twemoji Mozilla. ❤️ 🎉 💻", tags = new[] { "🚀 launch", "🎉 news" } },
            }, FidelityClass.Global),
            new("long_title_one_line", new
            {
                layout = new { titleMaxLines = 1, descriptionMaxLines = 1 },
                data = new
                {
                    title = "How we rebuilt our entire documentation pipeline around static output, Razor components and a very patient build server",
                    description = "A long title is clamped to the number of lines you choose, then ends in an ellipsis. This description is long enough to need clamping too.",
                },
            }),
            new("footer_off", new { layout = new { showFooter = false } }),
            new("tags_off_logo_top_right", new { layout = new { showTags = false, logoPosition = "TopRight" } }),
            new("logo_bottom_right_no_date", new { style = "minimal-dark", layout = new { logoPosition = "BottomRight", showDate = false, titleMaxLines = 2, descriptionMaxLines = 3 } }),
            new("logo_none_four_lines", new { layout = new { logoPosition = "None", titleMaxLines = 4, descriptionMaxLines = 4 } }),
            // Global thresholds: at 120px the browser breaks the last word mid-word ("ASP.N…") where the engine ends the line at "with…".
            // Known preview/engine divergence for words wider than the line; everything else matches.
            new("extreme_colors", new
            {
                vars = new Dictionary<string, string>
                {
                    ["--card-text"] = "#000000", ["--card-muted"] = "#00ff00", ["--card-accent"] = "#ffff00", ["--card-bg"] = "#ff00ff",
                    ["--card-chip-bg"] = "#00ffff", ["--card-chip-text"] = "#ff0000", ["--card-chip-border"] = "#0000ff",
                    ["--card-title-size"] = "120px", ["--card-desc-size"] = "12px", ["--card-padding-inline"] = "200px", ["--card-accent-bar"] = "40px",
                    ["--card-font-weight-title"] = "900",
                },
            }, FidelityClass.Global),
            new("custom_colors_jetbrains", new
            {
                font = "jetbrains-mono",
                vars = new Dictionary<string, string> { ["--card-bg"] = "#0b1020", ["--card-text"] = "#e6edf3", ["--card-muted"] = "#9fb0c3", ["--card-accent"] = "#22d3ee", ["--card-padding-inline"] = "120px" },
            }),
            new("named_template_collection", new { style = "gradient", template = "launch", mapping = "collection" }),
            new("named_template_single_class", new { template = "promo", templateClass = "PromoCard", layout = new { showTags = false } }),
        ]);
        return list;
    }
}
