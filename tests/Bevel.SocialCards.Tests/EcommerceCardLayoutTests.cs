using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bevel.SocialCards.Tests;

/// <summary>
/// Renders all ten Bevel &amp; Bottle share cards (6 products, 3 categories, home) from the sample's real Markdown, fonts,
/// photos and card.css with the real engine, and checks the pixels: text stays in the paper column, nothing is clamped
/// (the render equals one with a 12-line allowance) and the description never touches the footer.
/// </summary>
public sealed class EcommerceCardLayoutTests : IAsyncLifetime
{
    private const int PanelEdge = 570, TextLeft = 72, TextRight = 528, Width = 1200, Height = 630;
    private static readonly string Sample = RepoPaths.Combine("samples", "Bevel.Ecommerce");
    private static readonly string[] Photos = ["amber-softgels", "cedar-grain-capsules", "fieldwood-capsules", "glasshouse-capsules", "golden-hour-softgels", "vesper-rose-capsules", "hero-open-bottle"];

    private string _tmp = "";
    private WebApplication _real = null!, _loose = null!;

    private sealed record Card(string Route, string Title, string Description, string[] Tags, string Background);

    private static Dictionary<string, string> Front(string file)
    {
        var m = Regex.Match(File.ReadAllText(file).Replace("\r\n", "\n"), @"\A---\n(.*?)\n---\n", RegexOptions.Singleline);
        return m.Groups[1].Value.Split('\n').Where(l => l.Length > 0 && !char.IsWhiteSpace(l[0]) && l.Contains(':'))
            .ToDictionary(l => l[..l.IndexOf(':')].Trim(), l => l[(l.IndexOf(':') + 1)..].Trim().Trim('"'));
    }

    private static List<Card> Cards()
    {
        var cats = Directory.GetFiles(Path.Combine(Sample, "Data", "Categories"), "*.md").ToDictionary(f => Path.GetFileNameWithoutExtension(f)!, f => Front(f));
        var list = new List<Card>();
        foreach (var f in Directory.GetFiles(Path.Combine(Sample, "Data", "Products"), "*.md").OrderBy(f => f))
        {
            var p = Front(f);
            var price = "$" + (int.Parse(p["priceCents"]) / 100d).ToString("0.00", CultureInfo.InvariantCulture);
            list.Add(new("/cards/products/" + Path.GetFileNameWithoutExtension(f) + ".png", p["title"], p["summary"], [cats[p["categoryId"]]["title"], price], "img/products/" + p["image"]));
        }
        foreach (var (slug, c) in cats)
            list.Add(new("/cards/categories/" + slug + ".png", c["title"], c["summary"], [], "img/products/" + c["image"]));
        var site = File.ReadAllLines(Path.Combine(Sample, "Data", "Site", "site.yaml")).ToDictionary(l => l[..l.IndexOf(':')], l => l[(l.IndexOf(':') + 1)..].Trim());
        list.Add(new("/cards/home.png", site["title"], site["tagline"], [], "img/products/hero-open-bottle.jpg"));
        return list;
    }

    public static TheoryData<string> Routes => new(Cards().Select(c => c.Route).ToArray());

    private WebApplication Host(string webRoot, string? extraCss)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = Sample, WebRootPath = webRoot });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddBevel(o => { o.ExportOnStart = false; o.OutputPath = Path.Combine(_tmp, "out"); });
        builder.Services.AddBevelSocialCards(o =>
        {
            o.Style = SocialCardStyles.MinimalLight;
            o.SiteName = "Bevel & Bottle";
            o.Stylesheets.Add("css/card.css");
            if (extraCss is not null) o.Stylesheets.Add(extraCss);
            o.Fonts.Add(new SocialCardFont("Fraunces", "wwwroot/fonts/fraunces-latin.woff2", "600"));
        });
        var app = builder.Build();
        foreach (var c in Cards())
            app.MapSocialCard(c.Route, _ => new SocialCardData { Title = c.Title, Description = c.Description, Tags = [.. c.Tags], Background = c.Background });
        return app;
    }

    public async ValueTask InitializeAsync()
    {
        _tmp = Path.Combine(Path.GetTempPath(), "bevel-ecom-cards-" + Guid.NewGuid().ToString("N"));
        var loose = Path.Combine(_tmp, "loose");
        Directory.CreateDirectory(Path.Combine(loose, "css"));
        Directory.CreateDirectory(Path.Combine(loose, "img", "products"));
        // Same stylesheet with the line allowance lifted: the reference for "was anything clamped".
        var css = File.ReadAllText(Path.Combine(Sample, "wwwroot", "css", "card.css"));
        var lifted = Regex.Replace(css, @"line-clamp:\s*\d+;", "line-clamp: 12;");
        Assert.NotEqual(css, lifted); // card.css must keep a literal line-clamp, or this test measures nothing
        File.WriteAllText(Path.Combine(loose, "css", "card.css"), lifted + "\n.social-card__title { -webkit-line-clamp: 12; line-clamp: 12; }\n");
        foreach (var p in Photos)
            File.Copy(Path.Combine(Sample, "wwwroot", "img", "products", p + ".jpg"), Path.Combine(loose, "img", "products", p + ".jpg"));
        _real = Host(Path.Combine(Sample, "wwwroot"), null);
        _loose = Host(loose, null);
        await _real.StartAsync(TestContext.Current.CancellationToken);
        await _loose.StartAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _real.DisposeAsync();
        await _loose.DisposeAsync();
        if (Directory.Exists(_tmp)) Directory.Delete(_tmp, true);
    }

    private static async Task<byte[]> Render(WebApplication app, string route)
    {
        var res = await app.GetTestClient().GetAsync(route, TestContext.Current.CancellationToken);
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
    }

    private static bool IsInk(byte[] px, int x, int y)
    {
        var i = (y * Width + x) * 4;
        return Math.Abs(px[i] - 0xfb) > 24 || Math.Abs(px[i + 1] - 0xf8) > 24 || Math.Abs(px[i + 2] - 0xf2) > 24;
    }

    /// <summary>Vertical runs (start, end) of rows holding ink inside the text column, below the accent bar.</summary>
    private static List<(int Start, int End)> InkRuns(byte[] px)
    {
        var runs = new List<(int, int)>();
        int? start = null;
        for (var y = 20; y < Height; y++)
        {
            var ink = Enumerable.Range(TextLeft, TextRight - TextLeft).Any(x => IsInk(px, x, y));
            if (ink && start is null) start = y;
            if (!ink && start is { } s) { runs.Add((s, y - 1)); start = null; }
        }
        if (start is { } t) runs.Add((t, Height - 1));
        return runs;
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Card_text_is_unclamped_inside_the_paper_column_and_clear_of_the_footer(string route)
    {
        var card = Cards().Single(c => c.Route == route);
        var (w, h, px) = GoldenImage.Decode(await Render(_real, route));
        var (_, _, loosePx) = GoldenImage.Decode(await Render(_loose, route));
        Assert.Equal((Width, Height), (w, h));

        // 1. Nothing paints across the seam: columns just left of the photo are plain paper below the accent bar.
        for (var y = 20; y < Height; y++)
            for (var x = TextRight; x < PanelEdge; x++)
                Assert.False(IsInk(px, x, y), $"{route}: ink at ({x},{y}) between the text column and the photo");

        // 2. Nothing is clamped: the text column is pixel-identical to a render allowed 12 lines of title and description.
        for (var y = 20; y < Height; y++)
            for (var x = 0; x < PanelEdge; x++)
            {
                var i = (y * Width + x) * 4;
                Assert.True(px[i] == loosePx[i] && px[i + 1] == loosePx[i + 1] && px[i + 2] == loosePx[i + 2],
                    $"{route}: text column differs from the unclamped render at ({x},{y}); a line was cut off with an ellipsis");
            }

        // 3. Description to footer: the last runs are the footer (site name, plus the chip row when there are tags);
        //    the run before them is the description's last line and must leave at least 24px of air.
        var runs = InkRuns(px);
        var footerRuns = card.Tags.Length > 0 ? 2 : 1;
        Assert.True(runs.Count >= footerRuns + 2, $"{route}: expected title, description and footer text, found {runs.Count} ink runs");
        var lastDescription = runs[^(footerRuns + 1)];
        var firstFooter = runs[^footerRuns];
        Assert.True(firstFooter.Start - lastDescription.End >= 24, $"{route}: description ends at y={lastDescription.End}, footer starts at y={firstFooter.Start}");
        Assert.True(runs[^1].End <= Height - 40, $"{route}: footer reaches y={runs[^1].End}, inside the bottom safe margin");
    }
}
