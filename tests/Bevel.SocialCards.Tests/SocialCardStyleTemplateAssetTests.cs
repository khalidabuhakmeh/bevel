using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Bevel.SocialCards.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.SocialCards.Tests;

/// <summary>The files <c>dotnet new bevel-socialcard --style X</c> copies (design/ exports + package CSS): sizes, contrast, and the editable-copy flow.</summary>
public sealed partial class SocialCardStyleTemplateAssetTests
{
    private static readonly string[] ImageStyles = ["mesh", "blueprint", "geometric", "bevel"];
    public static TheoryData<string> Names => new(ImageStyles);

    [GeneratedRegex(@"/_card/bevel/styles/[a-z-]+/background\.png")]
    private static partial Regex BackgroundUrlRegex();

    [GeneratedRegex(@"(--[a-z-]+)\s*:\s*([^;]+);")]
    private static partial Regex VarRegex();

    private static string? Design() =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../design/social-cards")) is var d && Directory.Exists(d) ? d : null;

    private static string Dir() => Design() ?? throw new InvalidOperationException("design/social-cards not found");

    private static double Lum(int r, int g, int b)
    {
        static double C(int v8) { var v = v8 / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
        return 0.2126 * C(r) + 0.7152 * C(g) + 0.0722 * C(b);
    }

    private static double LumHex(string hex) => Lum(int.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
        int.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture), int.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    private static async Task<string> CssAsync(string name, CancellationToken ct) =>
        Encoding.UTF8.GetString((await EmbeddedSocialCardAssetSource.Instance.TryGetAsync(SocialCardPackageAssetUrls.StyleCss(name), ct))!.Bytes);

    [Theory]
    [MemberData(nameof(Names))]
    public void Template_background_files_exist_with_size_budgets(string name)
    {
        if (Design() is null) Assert.Skip("design/ not found");
        var b = Path.Combine(Dir(), "backgrounds");
        Assert.True(new FileInfo(Path.Combine(b, name + ".png")).Length < 200 * 1024);
        Assert.True(new FileInfo(Path.Combine(b, name + "@2x.png")).Length < 600 * 1024);
        if (name != "mesh") Assert.True(new FileInfo(Path.Combine(b, name + ".svg")).Length < 100 * 1024);
        Assert.True(File.Exists(Path.Combine(Dir(), "social-card-safe-area.svg")));
        Assert.True(File.Exists(Path.Combine(Dir(), "social-card-safe-area.png")));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task Copied_2x_background_is_2400x1260_and_title_area_contrast_holds(string name)
    {
        if (Design() is null) Assert.Skip("design/ not found");
        var ct = TestContext.Current.CancellationToken;
        var bytes = await File.ReadAllBytesAsync(Path.Combine(Dir(), "backgrounds", name + "@2x.png"), ct);
        Assert.Equal(2400, BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)));
        Assert.Equal(1260, BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)));
        var v = VarRegex().Matches(await CssAsync(name, ct)).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value.Trim());
        var img = TinyPng.Decode(bytes);
        // Title/description zone x72-1128, y96-500 (1x) = 2x coordinates; sample the 1st/99th luminance percentile (edges ignored).
        var lums = new List<double>();
        for (var y = 192; y < 1000; y += 2)
            for (var x = 144; x < 2256; x += 2)
            {
                var (r, g, b) = img.Pixel(x, y);
                lums.Add(Lum(r, g, b));
            }

        lums.Sort();
        double lo = lums[(int)(lums.Count * 0.01)], hi = lums[(int)(lums.Count * 0.99)];
        double Worst(string fg) { var f = LumHex(fg); return Math.Min((Math.Max(f, lo) + 0.05) / (Math.Min(f, lo) + 0.05), (Math.Max(f, hi) + 0.05) / (Math.Min(f, hi) + 0.05)); }
        Assert.True(Worst(v["--card-text"]) >= 4.5, $"{name}: title worst {Worst(v["--card-text"]):F2}");
        Assert.True(Worst(v["--card-muted"]) >= 3.0, $"{name}: muted worst {Worst(v["--card-muted"]):F2}");
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task Editable_copy_flow_uses_the_copied_background(string name)
    {
        if (Design() is null) Assert.Skip("design/ not found");
        var ct = TestContext.Current.CancellationToken;
        // Same transform the template staging applies: the copied style.css points at the user's wwwroot/cards/background.png.
        var css = BackgroundUrlRegex().Replace(await CssAsync(name, ct), "/_card/assets/cards/background.png");
        Assert.DoesNotContain("/_card/bevel/styles", css, StringComparison.Ordinal);
        var mem = new InMemorySocialCardAssetSource()
            .Add("/_card/assets/cards/style.css", Encoding.UTF8.GetBytes(css))
            .Add("/_card/assets/cards/background.png", await File.ReadAllBytesAsync(Path.Combine(Dir(), "backgrounds", name + ".png"), ct));
        var src = new CompositeSocialCardAssetSource(mem, EmbeddedSocialCardAssetSource.Instance);
        var snap = new SocialCardOptionsSnapshot(1200, 630, null, SocialCardLayoutMerge.Resolve((SocialCardLayout?)null), "auto", null, null, ["cards/style.css"]);
        var html = await SocialCardDocumentBuilder.BuildAsync(new SocialCardData { Title = "Copied style " + name, SiteName = "Bevel" }, snap, [], src, new ServiceCollection().AddLogging().BuildServiceProvider(), ct);
        var o = await new SocialCardHtmlEngine().RenderAsync(html, src, new SocialCardViewport(1200, 630), ct);
        Assert.Empty(o.Misses);
        Assert.Contains(o.ServedAssets, s => s.Url.EndsWith("cards/background.png", StringComparison.Ordinal));
    }
}
