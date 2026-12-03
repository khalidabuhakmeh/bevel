using System.Reflection;
using System.Text.RegularExpressions;
using Bevel.SocialCards;

namespace Bevel.Docs.Data;

/// <summary>A CSS custom property the builder may change. Only <c>--card-*</c> variables are controllable: never markup.</summary>
/// <param name="Name">Variable name, e.g. <c>--card-text</c>.</param>
/// <param name="Label">Control label.</param>
/// <param name="Kind"><c>color</c>, <c>length</c> (px), <c>number</c>, <c>weight</c> or <c>font-family</c>.</param>
/// <param name="Group">Fieldset the control belongs to.</param>
/// <param name="Default">Built-in default from <c>social-card.css</c>.</param>
public sealed record BuilderVariable(string Name, string Label, string Kind, string Group, string Default);

/// <summary>A starter style preset. <see cref="Variables"/> holds the RESOLVED value of every controllable variable (base default overridden by the preset).</summary>
/// <param name="Name">Preset name (<c>SocialCardStyles</c>).</param>
/// <param name="Css">The preset's <c>style.css</c>, byte for byte.</param>
/// <param name="ImageBacked">Whether the preset relies on a background image.</param>
/// <param name="BackgroundUrl">Root-relative docs-site URL of the background (no PathBase), or <c>null</c>.</param>
/// <param name="BackgroundCardPath">The URL the preset CSS uses (<c>/_card/bevel/styles/{name}/background.png</c>); rewrite it to <paramref name="BackgroundUrl"/> in previews.</param>
/// <param name="Variables">Resolved controllable variable values.</param>
public sealed record BuilderStyle(
    string Name,
    string Css,
    bool ImageBacked,
    string? BackgroundUrl,
    string? BackgroundCardPath,
    IReadOnlyDictionary<string, string> Variables);

/// <summary>A font file of a preset. <see cref="Url"/> is root-relative on the docs site; <see cref="CardAssetPath"/> is the path under the user's <c>wwwroot</c>.</summary>
public sealed record BuilderFontFile(string Url, string CardAssetPath, string Weight);

/// <summary>A font preset. <see cref="FontFaceCss"/> is the example stylesheet as the docs ship it (references <c>/_card/assets/…</c>).</summary>
/// <param name="Id">Stable id (hash key).</param>
/// <param name="Label">Control label.</param>
/// <param name="Family">CSS family name.</param>
/// <param name="FontFamilyValue">Value for <c>--card-font-family</c>.</param>
/// <param name="Bundled">True for Inter (shipped in the package: no <c>@font-face</c> or <c>o.Fonts</c> needed).</param>
/// <param name="Files">Font files.</param>
/// <param name="FontFaceCss">The example stylesheet to emit; empty for bundled. May hold only the font stack (no <c>@font-face</c>): see <paramref name="NeedsFontFace"/>.</param>
/// <param name="NeedsFontFace">True when <paramref name="FontFaceCss"/> has no <c>@font-face</c> (the page's <c>o.Fonts</c> registration emits it), so the builder must generate one from <paramref name="Family"/> and <paramref name="Files"/> for previews and the <c>@font-face</c> output.</param>
/// <param name="LicenseUrl">Root-relative URL of the license text, or <c>null</c>.</param>
public sealed record BuilderFontPreset(
    string Id,
    string Label,
    string Family,
    string FontFamilyValue,
    bool Bundled,
    IReadOnlyList<BuilderFontFile> Files,
    string FontFaceCss,
    bool NeedsFontFace,
    string? LicenseUrl);

/// <summary>A <c>SocialCardLayout</c> member. <see cref="Type"/> is <c>enum</c>, <c>bool</c> or <c>int</c>.</summary>
public sealed record BuilderLayoutParam(
    string Name,
    string Type,
    string Default,
    IReadOnlyList<string> Options,
    int? Min,
    int? Max);

/// <summary>A <c>SocialCardData</c> sample-text member the builder edits.</summary>
public sealed record BuilderDataField(string Name, string Type, string Default);

/// <summary>An engine-verified CSS feature the builder may emit.</summary>
public sealed record EngineSafeFeature(string Kind, string Name, string Note);

/// <summary>A safe-area zone on the 1200×630 canvas (see <c>design/social-cards/SAFE-AREA.md</c>).</summary>
public sealed record BuilderZone(string Name, int X1, int Y1, int X2, int Y2);

/// <summary>
///     Everything the social card builder needs, read from the package files at docs build time. Serialized into
///     <c>&lt;script type="application/json" id="social-card-builder-data"&gt;</c> by the builder page. Paths ending in
///     <c>Url</c> are root-relative without PathBase.
/// </summary>
/// <param name="Template"><c>DefaultSocialCard.razor</c> byte for byte; emitted to users as <c>SocialCard.razor</c>.</param>
/// <param name="TemplateFileName">File name to emit (<c>SocialCard.razor</c>).</param>
/// <param name="BaseCss"><c>social-card.css</c> byte for byte.</param>
/// <param name="Variables">Controllable variables with built-in defaults.</param>
/// <param name="Styles">The presets, <c>minimal-light</c> first.</param>
/// <param name="DefaultStyle">Default preset name.</param>
/// <param name="Fonts">Font presets.</param>
/// <param name="CardAssetPrefix">Prefix the example CSS uses for wwwroot files; previews rewrite it to the docs site's own <c>/</c>.</param>
/// <param name="LayoutParams">Controllable <c>SocialCardLayout</c> members with <c>BuiltIn</c> defaults.</param>
/// <param name="DataFields">Sample-text <c>SocialCardData</c> members.</param>
/// <param name="Whitelist">Engine-safe CSS features (the only ones the builder emits).</param>
/// <param name="Zones">Safe-area zones.</param>
/// <param name="SafeAreaOverlayUrl">Overlay SVG served by the docs site.</param>
/// <param name="Width">Card width.</param>
/// <param name="Height">Card height.</param>
public sealed record SocialCardBuilderBundle(
    string Template,
    string TemplateFileName,
    string BaseCss,
    IReadOnlyList<BuilderVariable> Variables,
    IReadOnlyList<BuilderStyle> Styles,
    string DefaultStyle,
    IReadOnlyList<BuilderFontPreset> Fonts,
    string CardAssetPrefix,
    IReadOnlyList<BuilderLayoutParam> LayoutParams,
    IReadOnlyList<BuilderDataField> DataFields,
    IReadOnlyList<EngineSafeFeature> Whitelist,
    IReadOnlyList<BuilderZone> Zones,
    string SafeAreaOverlayUrl,
    int Width,
    int Height);

/// <summary>
///     Loads <see cref="SocialCardBuilderBundle"/> from the package sources (read-only, <c>@/src/Bevel.SocialCards/…</c>), so the
///     builder cannot drift from the package. Every file is read through <see cref="BevelLoadContext"/>, which records it as a
///     prebuild input: editing <c>social-card.css</c>, a preset or the template reruns the prebuild on the next build.
///     Background images and the Inter subset are copied into <c>wwwroot/social-card-builder/</c> by the
///     <c>CopySocialCardBuilderAssets</c> target of <c>Bevel.Docs.csproj</c> (not committed).
/// </summary>
public sealed class SocialCardBuilderLoader : IBevelDataLoader<SocialCardBuilderBundle>
{
    public const string PackageRoot = "@/src/Bevel.SocialCards/";
    public const string AssetUrlRoot = "/social-card-builder/";
    public const string CardAssetPrefix = "/_card/assets/";
    public const string FontExamplesRoot = "docs/Bevel.Docs/wwwroot/fonts/social-card-examples/";

    public string Name => "SocialCardBuilder";

    /// <summary>The controllable variables (data, not markup). Defaults are read from <c>social-card.css</c>.</summary>
    private static readonly (string Name, string Label, string Kind, string Group)[] VariableSpecs =
    [
        ("--card-text", "Title and text color", "color", "Colors"),
        ("--card-muted", "Muted text color", "color", "Colors"),
        ("--card-accent", "Accent color", "color", "Colors"),
        ("--card-bg", "Background color", "color", "Colors"),
        ("--card-chip-bg", "Tag chip background", "color", "Colors"),
        ("--card-chip-text", "Tag chip text", "color", "Colors"),
        ("--card-chip-border", "Tag chip border", "color", "Colors"),
        ("--card-title-size", "Title size (px)", "length", "Type"),
        ("--card-desc-size", "Description size (px)", "length", "Type"),
        ("--card-font-weight-title", "Title weight", "weight", "Type"),
        ("--card-font-family", "Font family", "font-family", "Type"),
        ("--card-padding-inline", "Left/right padding (px, minimum 72)", "length", "Spacing"),
        ("--card-accent-bar", "Accent bar height (px)", "length", "Spacing"),
    ];

    /// <summary>Engine-safe CSS: Phase 0 findings (<c>.weave/research/og-engine-findings.md</c>) and the README "Authoring notes".</summary>
    public static readonly IReadOnlyList<EngineSafeFeature> Whitelist =
    [
        new("property", "display", "flex only (display:flex); no grid in the base template"),
        new("property", "flex-direction", ""), new("property", "flex-wrap", ""), new("property", "flex", ""),
        new("property", "align-items", ""), new("property", "justify-content", ""), new("property", "gap", ""),
        new("property", "position", "relative/absolute"), new("property", "top", ""), new("property", "left", ""),
        new("property", "right", ""), new("property", "bottom", ""),
        new("property", "width", ""), new("property", "height", ""), new("property", "box-sizing", ""),
        new("property", "margin", ""), new("property", "margin-top", ""), new("property", "margin-inline-start", ""),
        new("property", "padding", ""), new("property", "overflow", ""),
        new("property", "color", ""), new("property", "background-color", ""), new("property", "background-image", "url() and linear-gradient()"),
        new("property", "background-size", ""), new("property", "background-position", ""), new("property", "background-repeat", ""),
        new("property", "border-radius", ""), new("property", "box-shadow", ""),
        new("property", "font-family", ""), new("property", "font-size", ""), new("property", "font-weight", "variable fonts supported"),
        new("property", "line-height", ""), new("property", "letter-spacing", ""), new("property", "text-align", ""),
        new("property", "white-space", ""), new("property", "text-overflow", ""),
        new("property", "direction", "RTL via dir attribute"),
        new("property", "-webkit-line-clamp", "multi-line ellipsis"), new("property", "line-clamp", ""),
        new("property", "-webkit-box-orient", "vertical, used with -webkit-line-clamp"),
        new("feature", "custom-properties", "var(--card-*)"),
        new("feature", "flexbox", ""),
        new("feature", "gradients", "linear-gradient"),
        new("feature", "@font-face", "WOFF2 only; unicode-range supported"),
        new("feature", "variable-fonts", ""),
        new("feature", "rtl", "dir=\"rtl\" on the card and text elements"),
        new("feature", "colr-v0-emoji", "COLRv0 color fonts (COLRv1 is not supported)"),
    ];

    private static readonly BuilderZone[] Zones =
    [
        new("accent", 0, 0, 1200, 12),
        new("logo-top-left", 72, 28, 120, 76),
        new("logo-top-right", 1080, 28, 1128, 76),
        new("logo-bottom-right", 1080, 542, 1128, 590),
        new("title", 72, 96, 1128, 390),
        new("description", 72, 400, 1128, 500),
        new("footer", 72, 530, 1128, 576),
    ];

    public Task<SocialCardBuilderBundle> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var template = context.ReadAllText(PackageRoot + "Components/DefaultSocialCard.razor");
        var baseCss = context.ReadAllText(PackageRoot + "Components/social-card.css");
        var baseVars = ParseRoot(baseCss);

        var variables = VariableSpecs
            .Select(s => new BuilderVariable(s.Name, s.Label, s.Kind, s.Group,
                baseVars.TryGetValue(s.Name, out var v) ? Resolve(v, baseVars) : throw new InvalidOperationException($"social-card.css does not declare {s.Name}.")))
            .ToList();

        var styles = new List<BuilderStyle>();
        foreach (var style in SocialCardStyles.All)
        {
            var css = context.ReadAllText($"{PackageRoot}Assets/styles/{style.Name}/style.css");
            var overrides = ParseRoot(css);
            var resolved = variables.ToDictionary(v => v.Name, v => overrides.TryGetValue(v.Name, out var o) ? Resolve(o, baseVars) : v.Default);
            string? url = null;
            if (style.IsImageBacked)
            {
                // The copy lives in wwwroot (CopySocialCardBuilderAssets target); register the package source as the input.
                context.RegisterInputFile($"{PackageRoot}Assets/styles/{style.Name}/background.png");
                url = $"{AssetUrlRoot}styles/{style.Name}/background.png";
            }

            styles.Add(new BuilderStyle(style.Name, css, style.IsImageBacked, url, style.BackgroundResource, resolved));
        }

        context.RegisterInputFile(PackageRoot + "Assets/fonts/Inter.woff2");
        var fonts = LoadFonts(context);
        var layout = LayoutParams();
        var data = new BuilderDataField[]
        {
            new("title", "string", "Shipping static sites with ASP.NET Core"),
            new("description", "string", "Bevel turns Razor components and Markdown into fast, deployable static sites."),
            new("siteName", "string", "Bevel docs"),
            new("date", "date", "2026-12-03"),
            new("tags", "string[]", "Guide, Social cards"),
            new("dir", "string", "ltr"),
        };

        return Task.FromResult(new SocialCardBuilderBundle(template, "SocialCard.razor", baseCss, variables, styles,
            SocialCardStyles.MinimalLight.Name, fonts, CardAssetPrefix, layout, data, Whitelist, Zones,
            AssetUrlRoot + "social-card-safe-area.svg", 1200, 630));
    }

    private static List<BuilderFontPreset> LoadFonts(BevelLoadContext ctx)
    {
        string Css(string file) => ctx.ReadAllText("@/" + FontExamplesRoot + file);

        BuilderFontFile File(string name, string weight = "400")
        {
            ctx.RegisterInputFile("@/docs/Bevel.Docs/wwwroot/fonts/" + name);
            if (!System.IO.File.Exists(ctx.ResolveRepoPath("docs/Bevel.Docs/wwwroot/fonts/" + name)))
                throw new FileNotFoundException("Builder font file missing.", name);
            return new BuilderFontFile("/fonts/" + name, "fonts/" + name, weight);
        }

        string? License(string name)
        {
            ctx.RegisterInputFile("@/" + FontExamplesRoot + name);
            return "/fonts/social-card-examples/" + name;
        }

        string LicenseAtFonts(string name)
        {
            ctx.RegisterInputFile("@/docs/Bevel.Docs/wwwroot/fonts/" + name);
            return "/fonts/" + name;
        }

        var examples = "social-card-examples/";
        return
        [
            new("inter", "Inter (bundled)", "Inter", "Inter, Arimo, \"Helvetica Neue\", Arial, sans-serif", true,
                [new BuilderFontFile(AssetUrlRoot + "fonts/Inter.woff2", "", "100 900")], "", false, AssetUrlRoot + "fonts/Inter-OFL.txt"),
            new("jetbrains-mono", "JetBrains Mono", "JetBrains Mono", "\"JetBrains Mono\", Inter, Arimo, monospace", false,
                [File("JetBrainsMono-Bold.woff2", "700")],
                "@font-face {\n  font-family: \"JetBrains Mono\";\n  src: url(\"/_card/assets/fonts/JetBrainsMono-Bold.woff2\") format(\"woff2\");\n  font-weight: 700;\n}\n:root {\n  --card-font-family: \"JetBrains Mono\", Inter, Arimo, monospace;\n}\n",
                false, LicenseAtFonts("JetBrainsMono-OFL.txt")),
            new("noto-sans-arabic", "Noto Sans Arabic", "Noto Sans Arabic", "Inter, \"Noto Sans Arabic\", Arimo, sans-serif", false,
                [File(examples + "NotoSansArabic-subset.woff2")], Css("arabic.css"), true, License("OFL-NotoSansArabic.txt")),
            new("noto-sans-jp", "Noto Sans JP", "Noto Sans JP", "Inter, \"Noto Sans JP\", Arimo, sans-serif", false,
                [File(examples + "NotoSansJP-subset.woff2")], Css("japanese.css"), true, License("OFL-NotoSansJP.txt")),
            new("noto-sans-sc", "Noto Sans SC", "Noto Sans SC", "Inter, \"Noto Sans SC\", Arimo, sans-serif", false,
                [File(examples + "NotoSansSC-subset.woff2")], Css("chinese.css"), true, License("OFL-NotoSansSC.txt")),
            new("twemoji", "Twemoji Mozilla (emoji)", "Twemoji Mozilla", "\"Twemoji Mozilla\", Inter, Arimo, sans-serif", false,
                [File(examples + "TwemojiMozilla-subset.woff2")], Css("emoji.css"), false, License("TwemojiMozilla-LICENSE.md")),
        ];
    }

    private static List<BuilderLayoutParam> LayoutParams()
    {
        var builtIn = SocialCardLayout.BuiltIn;
        var result = new List<BuilderLayoutParam>();
        foreach (var p in typeof(SocialCardLayout).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            var type = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
            var name = char.ToLowerInvariant(p.Name[0]) + p.Name[1..];
            var value = p.GetValue(builtIn)!;
            if (type.IsEnum)
                result.Add(new(name, "enum", value.ToString()!, Enum.GetNames(type), null, null));
            else if (type == typeof(bool))
                result.Add(new(name, "bool", value.ToString()!.ToLowerInvariant(), [], null, null));
            else if (type == typeof(int))
                result.Add(new(name, "int", value.ToString()!, [], 1, 4));
        }

        return result;
    }

    /// <summary>Replaces a whole-value <c>var(--x)</c> with the base declaration of <c>--x</c> (e.g. <c>--card-padding-inline: var(--card-padding)</c> → <c>72px</c>).</summary>
    private static string Resolve(string value, Dictionary<string, string> baseVars)
        => Regex.Match(value, @"^var\((--[a-z0-9-]+)\)$") is { Success: true } m && baseVars.TryGetValue(m.Groups[1].Value, out var r) ? r : value;

    /// <summary>Custom properties declared in the first <c>:root { … }</c> block (comments stripped).</summary>
    public static Dictionary<string, string> ParseRoot(string css)
    {
        var clean = CommentRegexValue.Replace(css, "");
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var m = RootBlockRegexValue.Match(clean);
        if (!m.Success) return result;
        foreach (Match d in DeclRegexValue.Matches(m.Groups[1].Value))
            result[d.Groups[1].Value] = d.Groups[2].Value.Trim();
        return result;
    }

    private static readonly Regex CommentRegexValue = new(@"/\*.*?\*/", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex RootBlockRegexValue = new(@":root\s*\{(.*?)\n\}", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex DeclRegexValue = new(@"(--[a-z0-9-]+)\s*:\s*((?:[^;()]|\([^)]*\))+);", RegexOptions.Compiled);
}
