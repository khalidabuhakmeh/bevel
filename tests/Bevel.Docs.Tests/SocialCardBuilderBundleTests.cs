using System.Text.RegularExpressions;
using Bevel.Docs.Data;
using Bevel.SocialCards;

namespace Bevel.Docs.Tests;

public sealed class SocialCardBuilderBundleTests
{
    private static readonly string Root = RepoRoot();
    private static readonly SocialCardBuilderBundle Bundle = Load();

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Bevel"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    private static SocialCardBuilderBundle Load()
        => new SocialCardBuilderLoader()
            .LoadAsync(new BevelLoadContext(Path.Combine(Root, "docs", "Bevel.Docs"))).GetAwaiter().GetResult();

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Root, .. parts]));

    [Fact]
    public void Template_and_base_css_equal_the_package_files()
    {
        Assert.Equal(Read("src", "Bevel.SocialCards", "Components", "DefaultSocialCard.razor"), Bundle.Template);
        Assert.Equal(Read("src", "Bevel.SocialCards", "Components", "social-card.css"), Bundle.BaseCss);
        Assert.Contains("@inherits SocialCardComponent", Bundle.Template);
        Assert.Equal("SocialCard.razor", Bundle.TemplateFileName);
    }

    [Fact]
    public void All_seven_styles_are_present_with_variables_and_source_css()
    {
        Assert.Equal(SocialCardStyles.All.Select(static s => s.Name), Bundle.Styles.Select(static s => s.Name));
        Assert.Equal(7, Bundle.Styles.Count);
        Assert.Equal("minimal-light", Bundle.DefaultStyle);
        foreach (var style in Bundle.Styles)
        {
            Assert.Equal(Read("src", "Bevel.SocialCards", "Assets", "styles", style.Name, "style.css"), style.Css);
            Assert.Equal(Bundle.Variables.Select(static v => v.Name).Order(), style.Variables.Keys.Order());
            Assert.All(style.Variables.Values, static v => Assert.NotEmpty(v));
            Assert.Equal(SocialCardStyles.Find(style.Name)!.IsImageBacked, style.ImageBacked);
        }

        Assert.Equal("#a78bfa", Bundle.Styles.Single(static s => s.Name == "mesh").Variables["--card-accent"]);
        Assert.Equal("112px", Bundle.Styles.Single(static s => s.Name == "bevel").Variables["--card-padding-inline"]);
        Assert.Equal("72px", Bundle.Styles.Single(static s => s.Name == "minimal-light").Variables["--card-padding-inline"]);
    }

    [Fact]
    public void Image_backgrounds_exist_in_the_package_and_are_copied_into_wwwroot()
    {
        foreach (var style in Bundle.Styles.Where(static s => s.ImageBacked))
        {
            Assert.True(File.Exists(Path.Combine(Root, "src", "Bevel.SocialCards", "Assets", "styles", style.Name, "background.png")));
            Assert.Equal($"/social-card-builder/styles/{style.Name}/background.png", style.BackgroundUrl);
            Assert.Contains(style.BackgroundCardPath!, style.Css);
            Assert.True(File.Exists(Path.Combine(Root, "docs", "Bevel.Docs", "wwwroot" + style.BackgroundUrl)), style.BackgroundUrl);
        }

        Assert.All(Bundle.Styles.Where(static s => !s.ImageBacked), static s => Assert.Null(s.BackgroundUrl));
        Assert.True(File.Exists(Path.Combine(Root, "docs", "Bevel.Docs", "wwwroot" + Bundle.SafeAreaOverlayUrl)));
    }

    [Fact]
    public void Variables_have_defaults_from_the_base_css_and_are_card_variables()
    {
        Assert.NotEmpty(Bundle.Variables);
        Assert.All(Bundle.Variables, static v => Assert.StartsWith("--card-", v.Name));
        Assert.Equal("#0f172a", Bundle.Variables.Single(static v => v.Name == "--card-text").Default);
        Assert.Equal(Bundle.Variables.Count, Bundle.Variables.Select(static v => v.Name).Distinct().Count());
    }

    [Fact]
    public void Layout_params_mirror_SocialCardLayout()
    {
        var names = Bundle.LayoutParams.Select(static p => p.Name).Order().ToList();
        Assert.Equal(["descriptionMaxLines", "logoPosition", "showDate", "showFooter", "showTags", "titleMaxLines"], names);
        Assert.Equal("TopLeft", Bundle.LayoutParams.Single(static p => p.Name == "logoPosition").Default);
        Assert.Contains("BottomRight", Bundle.LayoutParams.Single(static p => p.Name == "logoPosition").Options);
        Assert.Equal("3", Bundle.LayoutParams.Single(static p => p.Name == "titleMaxLines").Default);
        Assert.Equal("true", Bundle.LayoutParams.Single(static p => p.Name == "showTags").Default);
        Assert.Contains(Bundle.DataFields, static f => f.Name == "dir");
    }

    [Fact]
    public void Whitelist_is_non_empty_and_covers_every_property_the_base_css_uses()
    {
        Assert.NotEmpty(Bundle.Whitelist);
        var allowed = Bundle.Whitelist.Where(static w => w.Kind == "property").Select(static w => w.Name).ToHashSet();
        var css = Regex.Replace(Bundle.BaseCss, @"/\*.*?\*/", "", RegexOptions.Singleline);
        var used = Regex.Matches(css, @"^\s*([a-z-]+)\s*:", RegexOptions.Multiline).Select(static m => m.Groups[1].Value)
            .Where(static n => !n.StartsWith("--"));
        Assert.All(used.Distinct(), n => Assert.Contains(n, allowed));
        Assert.Contains(Bundle.Whitelist, static w => w.Name == "@font-face");
    }

    [Fact]
    public void Font_presets_resolve_to_existing_files()
    {
        Assert.Equal(["inter", "jetbrains-mono", "noto-sans-arabic", "noto-sans-jp", "noto-sans-sc", "twemoji"],
            Bundle.Fonts.Select(static f => f.Id));
        var wwwroot = Path.Combine(Root, "docs", "Bevel.Docs", "wwwroot");
        foreach (var font in Bundle.Fonts)
        {
            Assert.NotEmpty(font.Files);
            foreach (var file in font.Files)
                Assert.True(File.Exists(Path.Combine(wwwroot, file.Url.TrimStart('/'))), file.Url);
            if (font.LicenseUrl is not null)
                Assert.True(File.Exists(Path.Combine(wwwroot, font.LicenseUrl.TrimStart('/'))), font.LicenseUrl);
            // Non-bundled presets reference the same files through the card asset prefix.
            Assert.Equal(!font.Bundled && !Regex.IsMatch(font.FontFaceCss, @"@font-face\s*\{"), font.NeedsFontFace);
            if (Regex.IsMatch(font.FontFaceCss, @"@font-face\s*\{"))
                foreach (var file in font.Files)
                    Assert.Contains(Bundle.CardAssetPrefix + file.CardAssetPath, font.FontFaceCss);
        }

        Assert.Equal(Read("docs", "Bevel.Docs", "wwwroot", "fonts", "social-card-examples", "arabic.css"),
            Bundle.Fonts.Single(static f => f.Id == "noto-sans-arabic").FontFaceCss);
        Assert.True(Bundle.Fonts.Single(static f => f.Id == "inter").Bundled);
    }

    public static TheoryData<string, string> CommittedAssetCopies()
    {
        const string dest = "docs/Bevel.Docs/wwwroot/social-card-builder/";
        var data = new TheoryData<string, string>();
        foreach (var style in new[] { "mesh", "blueprint", "geometric", "bevel" })
            data.Add($"src/Bevel.SocialCards/Assets/styles/{style}/background.png", $"{dest}styles/{style}/background.png");
        data.Add("src/Bevel.SocialCards/Assets/fonts/Inter.woff2", $"{dest}fonts/Inter.woff2");
        data.Add("src/Bevel.SocialCards/Assets/fonts/Inter-OFL.txt", $"{dest}fonts/Inter-OFL.txt");
        data.Add("design/social-cards/social-card-safe-area.svg", $"{dest}social-card-safe-area.svg");
        return data;
    }

    [Theory]
    [MemberData(nameof(CommittedAssetCopies))]
    public void Committed_builder_assets_are_byte_identical_to_their_sources(string source, string copy)
    {
        var sourcePath = Path.Combine(Root, source);
        var copyPath = Path.Combine(Root, copy);
        var fix = $"Run: cp {source} {copy}   (or eng/social-card-assets.sh --export to refresh all)";
        Assert.True(File.Exists(copyPath), $"Missing {copy}. {fix}");
        Assert.True(File.ReadAllBytes(sourcePath).AsSpan().SequenceEqual(File.ReadAllBytes(copyPath)), $"{copy} differs from {source}. {fix}");
    }
}
