using System.Text.Json;
using System.Text.RegularExpressions;

namespace Bevel.Ecommerce.UiTests;

/// <summary>
/// Builds isolated copies of the sample with edited Markdown. Proves that front matter alone drives the catalog and pages, and that
/// invalid data fails the BUILD (never ships). The live sample and its dataset are untouched.
/// </summary>
[Collection(EcommerceSiteCollection.Name)]
[Trait("Category", "Variant")]
public sealed class DataValidationTests
{
    [Fact]
    public async Task Front_matter_edits_drive_catalog_pages_json_ld_and_cards()
    {
        var v = new VariantSite("frontmatter");
        v.EditFrontMatter("vesper-rose-capsules", "priceCents", "3550");
        v.EditFrontMatter("vesper-rose-capsules", "title", "Vesper Rose Capsules Reserve");
        v.EditFrontMatter("golden-hour-softgels", "available", "false");
        v.EditFrontMatter("fieldwood-capsules", "categoryId", "softgels");
        await v.ExportAsync();

        var site = new ExportedSite(v.Output);
        var cat = JsonDocument.Parse(File.ReadAllText(Path.Combine(v.Output, "catalog.json"))).RootElement
            .GetProperty("products").EnumerateArray().ToDictionary(p => p.GetProperty("sku").GetString()!);
        Assert.Equal(3550, cat["BB-ROSE-60"].GetProperty("priceCents").GetInt32());
        Assert.Equal("Vesper Rose Capsules Reserve", cat["BB-ROSE-60"].GetProperty("title").GetString());
        Assert.False(cat["BB-GOLD-60"].GetProperty("available").GetBoolean());
        Assert.Equal("Softgels", cat["BB-FIELD-60"].GetProperty("category").GetString());

        var page = site.Html("/products/vesper-rose-capsules");
        Assert.Contains("data-cents=\"3550\">$35.50<", page);
        Assert.Contains("<h1>Vesper Rose Capsules Reserve</h1>", page);
        var offer = ExportedSite.JsonLdNodes(page, "Product").Single().GetProperty("offers");
        Assert.Equal(35.50m, offer.GetProperty("price").GetDecimal());

        var gold = site.Html("/products/golden-hour-softgels");
        Assert.DoesNotContain("data-add-to-cart", Regex.Match(gold, @"product__actions"".*?</div>", RegexOptions.Singleline).Value);
        Assert.Contains("Sold out", gold);
        Assert.Equal("https://schema.org/OutOfStock",
            ExportedSite.JsonLdNodes(gold, "Product").Single().GetProperty("offers").GetProperty("availability").GetString());

        Assert.Contains("data-sku=\"BB-FIELD-60\"", site.Html("/categories/softgels"));
        Assert.DoesNotContain("data-sku=\"BB-FIELD-60\"", site.Html("/categories/botanicals"));
        Assert.True(File.Exists(Path.Combine(v.Output, "cards", "products", "vesper-rose-capsules.png")));
        Assert.Contains("products/vesper-rose-capsules</loc>", File.ReadAllText(Path.Combine(v.Output, "sitemap.xml")));
    }

    public static IEnumerable<TheoryDataRow<string, string, string, string, string>> InvalidCases() =>
    [
        new("dup-sku", "glasshouse-capsules", "sku", "BB-ROSE-60", "BEVEL079"),
        new("missing-category", "glasshouse-capsules", "categoryId", "does-not-exist", "does-not-exist"),
        new("zero-price", "glasshouse-capsules", "priceCents", "0", "priceCents must be between 1"),
        new("negative-price", "glasshouse-capsules", "priceCents", "-5", "priceCents must be between 1"),
        new("huge-price", "glasshouse-capsules", "priceCents", "10000001", "priceCents must be between 1"),
        new("fractional-price", "glasshouse-capsules", "priceCents", "12.5", "priceCents"),
        new("text-price", "glasshouse-capsules", "priceCents", "cheap", "priceCents"),
        new("bad-sku", "glasshouse-capsules", "sku", "bad sku!", "sku"),
        new("blank-alt", "glasshouse-capsules", "imageAlt", "\"\"", "imageAlt"),
        new("missing-image", "glasshouse-capsules", "image", "no-such-photo.jpg", "does not exist"),
        new("bad-currency", "glasshouse-capsules", "priceCents", "3200\ncurrency: EUR", "only USD"),
    ];

    [Theory, MemberData(nameof(InvalidCases))]
    public async Task Invalid_product_data_fails_the_build(string name, string slug, string key, string value, string expected)
    {
        var v = new VariantSite("invalid-" + name);
        v.EditFrontMatter(slug, key, value);
        var r = await v.BuildAsync();
        Assert.NotEqual(0, r.ExitCode);
        Assert.Matches(@"error", r.Output);
        Assert.Contains(expected, r.Output, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Unmodified_copy_builds_cleanly_proving_the_failures_come_from_the_edits()
    {
        var v = new VariantSite("control");
        var r = await v.BuildAsync();
        Assert.True(r.ExitCode == 0, r.Output);
        Assert.DoesNotMatch(new Regex(@"\berror\b"), r.Output.Replace("0 Error(s)", ""));
    }
}
