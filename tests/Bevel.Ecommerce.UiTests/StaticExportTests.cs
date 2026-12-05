using System.Text.Json;
using System.Text.RegularExpressions;

namespace Bevel.Ecommerce.UiTests;

/// <summary>Checks on the exported files themselves (no browser needed): routes, catalog, JSON-LD, images, cards, SEO, PathBase.</summary>
[Collection(EcommerceSiteCollection.Name)]
public sealed class StaticExportTests(EcommerceSiteFixture site)
{
    private const string PB = EcommerceSiteFixture.PathBase;
    private readonly ExportedSite _site = new(site.SiteDirectory);
    private static readonly List<AuthoredProduct> Authored = SiteData.ReadProducts(EcommerceSiteFixture.SampleDir);

    public static IEnumerable<TheoryDataRow<string>> Routes() =>
        new[] { "/", "/shop", "/categories", "/cart", "/checkout", "/checkout/confirmation", "/credits", "/404.html" }
            .Concat(EcommerceSiteFixture.CategorySlugs.Select(s => "/categories/" + s))
            .Concat(EcommerceSiteFixture.Slugs.Select(s => "/products/" + s))
            .Select(r => new TheoryDataRow<string>(r));

    [Theory, MemberData(nameof(Routes))]
    public void Route_is_exported_and_is_a_complete_document(string route)
    {
        var html = _site.Html(route);
        Assert.Matches(@"(?i)^\s*<!doctype html>", html);
        Assert.Contains("<title>", html);
        Assert.Matches(@"<html[^>]*\blang=""en""", html);
        // The confirmation shell is filled in by cart.js, which supplies its h1 (asserted in the browser tests).
        if (route != "/checkout/confirmation") Assert.Contains("<h1", html);
    }

    [Fact]
    public void Data_files_and_assets_are_exported()
    {
        foreach (var f in new[] { "catalog.json", "sitemap.xml", "robots.txt", "js/cart.js", "cards/home.png", "img/logo.png" })
            Assert.True(File.Exists(Path.Combine(site.SiteDirectory, f)), f);
    }

    [Fact]
    public void Authored_data_has_the_expected_shape()
    {
        Assert.Equal(6, Authored.Count);
        Assert.Equal(EcommerceSiteFixture.Slugs.Order(), Authored.Select(a => a.Slug).Order());
        Assert.Single(Authored, a => !a.Available);
        Assert.Equal(3, Authored.Select(a => a.CategoryId).Distinct().Count());
        Assert.Equal(Authored.Count, Authored.Select(a => a.Sku).Distinct().Count());
    }

    // ---- catalog consistency -------------------------------------------------------------------------------------

    private JsonElement Catalog() => JsonDocument.Parse(File.ReadAllText(Path.Combine(site.SiteDirectory, "catalog.json"))).RootElement;

    [Fact]
    public void Catalog_matches_the_front_matter_exactly()
    {
        var c = Catalog();
        Assert.Equal(1, c.GetProperty("schema").GetInt32());
        Assert.Equal("USD", c.GetProperty("currency").GetString());
        Assert.Equal(10, c.GetProperty("maxQuantity").GetInt32());
        Assert.Equal(20, c.GetProperty("maxLines").GetInt32());
        var ship = c.GetProperty("shipping");
        Assert.Equal(600, ship.GetProperty("flatRateCents").GetInt32());
        Assert.Equal(7500, ship.GetProperty("freeOverCents").GetInt32());

        var products = c.GetProperty("products").EnumerateArray().ToDictionary(p => p.GetProperty("sku").GetString()!);
        Assert.Equal(Authored.Count, products.Count);
        foreach (var a in Authored)
        {
            var p = products[a.Sku];
            Assert.Equal(a.Slug, p.GetProperty("slug").GetString());
            Assert.Equal(a.Title, p.GetProperty("title").GetString());
            Assert.Equal(JsonValueKind.Number, p.GetProperty("priceCents").ValueKind); // integer cents, never a float string
            Assert.Equal(a.PriceCents, p.GetProperty("priceCents").GetInt32());
            Assert.Equal(a.Available, p.GetProperty("available").GetBoolean());
            Assert.Equal($"{PB}/products/{a.Slug}", p.GetProperty("url").GetString());
        }
    }

    [Fact]
    public void Catalog_prices_equal_the_prices_printed_on_every_page()
    {
        foreach (var a in Authored)
        {
            var product = _site.Html("/products/" + a.Slug);
            Assert.Contains($"data-sku=\"{a.Sku}\"", product);
            Assert.Contains($"data-cents=\"{a.PriceCents}\">{SiteData.Usd(a.PriceCents)}<", product);
            Assert.Contains($"<h1>{System.Net.WebUtility.HtmlEncode(a.Title)}</h1>", product);
        }
        var shop = _site.Html("/shop");
        foreach (var a in Authored)
            Assert.Contains($"data-sku=\"{a.Sku}\"", shop);
    }

    [Fact]
    public void Product_page_state_follows_availability()
    {
        foreach (var a in Authored)
        {
            var html = _site.Html("/products/" + a.Slug);
            var actions = Regex.Match(html, @"product__actions"".*?</div>", RegexOptions.Singleline).Value;
            var hasAdd = actions.Contains("data-add-to-cart");
            Assert.Equal(a.Available, hasAdd);
            if (!a.Available) Assert.Contains("Sold out", html);
        }
    }

    // ---- JSON-LD ----------------------------------------------------------------------------------------------------

    [Fact]
    public void Product_JsonLd_has_a_correct_Product_and_Offer()
    {
        foreach (var a in Authored)
        {
            var html = _site.Html("/products/" + a.Slug);
            var node = Assert.Single(ExportedSite.JsonLdNodes(html, "Product"));
            Assert.Equal(a.Title, node.GetProperty("name").GetString());
            Assert.Equal(a.Sku, node.GetProperty("sku").GetString());
            Assert.Equal($"{EcommerceSiteFixture.SiteOrigin}{PB}/products/{a.Slug}", node.GetProperty("url").GetString());
            Assert.StartsWith(EcommerceSiteFixture.SiteOrigin + PB + "/img/products/", node.GetProperty("image").ToString());
            var offer = node.GetProperty("offers");
            Assert.Equal("Offer", offer.GetProperty("@type").GetString());
            Assert.Equal("USD", offer.GetProperty("priceCurrency").GetString());
            Assert.Equal(a.PriceCents / 100m, offer.GetProperty("price").GetDecimal());
            Assert.Equal(a.Available ? "https://schema.org/InStock" : "https://schema.org/OutOfStock", offer.GetProperty("availability").GetString());
            Assert.Equal(node.GetProperty("url").GetString(), offer.GetProperty("url").GetString());
        }
    }

    [Fact]
    public void Product_JsonLd_ids_do_not_repeat_the_PathBase()
    {
        // Regression guard: every JSON-LD @id/url must sit under origin + PathBase exactly once.
        foreach (var slug in EcommerceSiteFixture.Slugs)
        {
            var html = _site.Html("/products/" + slug);
            foreach (var block in ExportedSite.JsonLd(html))
                Assert.DoesNotContain(PB + PB, block.ToString());
            Assert.Equal($"{EcommerceSiteFixture.SiteOrigin}{PB}/", ExportedSite.JsonLdNodes(html, "BreadcrumbList").Single()
                .GetProperty("itemListElement")[0].GetProperty("item").GetString());
        }
    }

    [Fact]
    public void Product_pages_have_breadcrumbs_and_Organization()
    {
        var html = _site.Html("/products/" + Authored[0].Slug);
        Assert.NotEmpty(ExportedSite.JsonLdNodes(html, "BreadcrumbList"));
        Assert.NotEmpty(ExportedSite.JsonLdNodes(html, "Organization"));
        Assert.NotEmpty(ExportedSite.JsonLdNodes(html, "WebSite"));
    }

    [Fact]
    public void Non_product_pages_do_not_claim_a_Product()
    {
        foreach (var r in new[] { "/", "/shop", "/cart", "/checkout", "/credits" })
            Assert.Empty(ExportedSite.JsonLdNodes(_site.Html(r), "Product"));
    }

    // ---- images and cards -------------------------------------------------------------------------------------------

    [Fact]
    public void Every_local_URL_in_every_page_resolves_to_an_exported_file()
    {
        var missing = new List<string>();
        var checkedUrls = 0;
        foreach (var file in _site.AllHtmlFiles().Where(f => !f.Contains(Path.DirectorySeparatorChar + "pagefind" + Path.DirectorySeparatorChar)))
            foreach (var url in ExportedSite.RootRelativeUrls(File.ReadAllText(file)).Distinct())
            {
                if (url.StartsWith("//")) { missing.Add($"{Path.GetRelativePath(site.SiteDirectory, file)}: protocol-relative {url}"); continue; }
                var target = _site.FileForUrl(url, PB);
                checkedUrls++;
                if (target is null) missing.Add($"{Path.GetRelativePath(site.SiteDirectory, file)}: outside PathBase {url}");
                else if (!File.Exists(target) && !url.Contains("/pagefind/")) missing.Add($"{Path.GetRelativePath(site.SiteDirectory, file)}: missing {url}");
            }
        Assert.True(checkedUrls > 100, "expected many URLs, got " + checkedUrls);
        Assert.True(missing.Count == 0, string.Join("\n", missing.Take(30)));
    }

    [Fact]
    public void Product_images_are_responsive_pictures_with_real_variants_and_alt_text()
    {
        foreach (var slug in EcommerceSiteFixture.Slugs)
        {
            var html = _site.Html("/products/" + slug);
            var pic = Regex.Match(html, @"<picture>.*?</picture>", RegexOptions.Singleline).Value;
            Assert.NotEmpty(pic);
            var srcset = Regex.Match(pic, @"<source type=""image/webp"" srcset=""([^""]+)""").Groups[1].Value;
            var parts = srcset.Split(',').Select(s => s.Trim().Split(' ')).ToList();
            Assert.True(parts.Count >= 3, $"{slug}: srcset has {parts.Count} candidates");
            foreach (var p in parts)
            {
                Assert.Matches(@"^\d+w$", p[1]);
                var file = _site.FileForUrl(p[0], PB)!;
                Assert.True(File.Exists(file), "missing variant " + p[0]);
                Assert.True(new FileInfo(file).Length > 1000, "empty variant " + p[0]);
            }
            Assert.Matches(@"<img src=""[^""]+\.jpg"" width=""\d+"" height=""\d+"" alt=""[^""]{10,}""", pic);
        }
    }

    [Fact]
    public void Every_img_has_an_alt_attribute_and_dimensions()
    {
        foreach (var file in _site.AllHtmlFiles().Where(f => !f.Contains("pagefind")))
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"<img\b[^>]*>"))
            {
                Assert.Contains(" alt=", m.Value);
                Assert.Matches(@"\bwidth=""\d+""", m.Value);
            }
    }

    [Fact]
    public void Markdown_body_images_are_optimized_too()
    {
        var html = _site.Html("/products/cedar-grain-capsules");
        Assert.Matches(@"<source type=""image/webp"" srcset=""[^""]*detail-linen-capsules\.\d+w\.", html);
    }

    [Fact]
    public void Social_cards_exist_as_1200x630_PNGs_and_pages_point_to_them()
    {
        var pages = EcommerceSiteFixture.Slugs.Select(s => ("/products/" + s, $"/cards/products/{s}.png"))
            .Concat(EcommerceSiteFixture.CategorySlugs.Select(s => ("/categories/" + s, $"/cards/categories/{s}.png")))
            .Concat([("/", "/cards/home.png"), ("/cart", "/cards/home.png"), ("/shop", "/cards/home.png")]);
        foreach (var (route, card) in pages)
        {
            var html = _site.Html(route);
            var og = ExportedSite.Meta(html, "property", "og:image");
            Assert.Equal($"{EcommerceSiteFixture.SiteOrigin}{PB}{card}", og);
            Assert.Equal("summary_large_image", ExportedSite.Meta(html, "name", "twitter:card"));
            var path = _site.FileForUrl(og!, PB)!;
            Assert.True(File.Exists(path), path);
            Assert.Equal((1200, 630), SiteData.PngSize(path));
        }
    }

    [Fact]
    public void Page_metadata_is_per_page_and_canonical()
    {
        foreach (var a in Authored)
        {
            var html = _site.Html("/products/" + a.Slug);
            Assert.Contains(System.Net.WebUtility.HtmlEncode(a.Title), Regex.Match(html, "<title>(.*?)</title>").Groups[1].Value);
            var descriptions = Regex.Matches(html, @"<meta name=""description""[^>]*>").Select(m => m.Value).ToList();
            Assert.True(descriptions.Count == 1, $"{a.Slug}: {descriptions.Count} meta description tags (expected exactly 1, the product summary)");
            Assert.Contains(System.Net.WebUtility.HtmlEncode(a.Summary), descriptions[0]);
        }
    }

    // ---- SEO surfaces -----------------------------------------------------------------------------------------------

    [Fact]
    public void Cart_checkout_and_confirmation_are_noindex_and_not_in_the_sitemap()
    {
        foreach (var r in new[] { "/cart", "/checkout", "/checkout/confirmation" })
            Assert.Equal("noindex, nofollow", ExportedSite.Meta(_site.Html(r), "name", "robots"));
        var sitemap = File.ReadAllText(Path.Combine(site.SiteDirectory, "sitemap.xml"));
        Assert.DoesNotContain("/cart", sitemap);
        Assert.DoesNotContain("/checkout", sitemap);
        Assert.DoesNotContain("404", sitemap);
        Assert.DoesNotContain("catalog.json", sitemap);
        var locs = Regex.Matches(sitemap, "<loc>(.*?)</loc>").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(1 + 1 + 1 + 3 + 6 + 1, locs.Count); // home, shop, categories index, 3 categories, 6 products, credits
        Assert.All(locs, l => Assert.StartsWith($"{EcommerceSiteFixture.SiteOrigin}{PB}/", l));
        foreach (var s in EcommerceSiteFixture.Slugs) Assert.Contains($"{PB}/products/{s}</loc>", sitemap);
    }

    [Fact]
    public void Indexable_pages_are_not_noindex()
    {
        foreach (var r in new[] { "/", "/shop", "/products/" + Authored[0].Slug, "/categories/softgels" })
            Assert.DoesNotContain("noindex", _site.Html(r));
    }

    [Fact]
    public void Robots_txt_disallows_cart_and_checkout_under_the_PathBase_and_names_the_sitemap()
    {
        var robots = File.ReadAllText(Path.Combine(site.SiteDirectory, "robots.txt"));
        Assert.Contains($"Disallow: {PB}/cart", robots);
        Assert.Contains($"Disallow: {PB}/checkout", robots);
        Assert.Contains($"Sitemap: {EcommerceSiteFixture.SiteOrigin}{PB}/sitemap.xml", robots);
    }

    [Fact]
    public void Only_product_pages_are_in_the_search_index_scope()
    {
        foreach (var s in EcommerceSiteFixture.Slugs) Assert.Contains("data-pagefind-body", _site.Html("/products/" + s));
        foreach (var r in new[] { "/cart", "/checkout", "/checkout/confirmation", "/shop" })
            Assert.DoesNotContain("data-pagefind-body", _site.Html(r));
    }

    // ---- PathBase ---------------------------------------------------------------------------------------------------

    [Fact]
    public void Body_config_attributes_and_all_site_links_carry_the_PathBase()
    {
        var body = Regex.Match(_site.Html("/cart"), "<body[^>]*>").Value;
        Assert.Contains($"data-shop-catalog=\"{PB}/catalog.json\"", body);
        Assert.Contains($"data-shop-cart=\"{PB}/cart\"", body);
        Assert.Contains($"data-shop-checkout=\"{PB}/checkout\"", body);
        Assert.Contains($"data-shop-confirmation=\"{PB}/checkout/confirmation\"", body);
        Assert.Contains($"data-shop-home=\"{PB}/shop\"", body);
        foreach (var file in _site.AllHtmlFiles().Where(f => !f.Contains("pagefind")))
            foreach (var url in ExportedSite.RootRelativeUrls(File.ReadAllText(file)))
                Assert.True(url.StartsWith(PB + "/") || url == PB, $"{Path.GetFileName(Path.GetDirectoryName(file))}: {url} escapes {PB}");
    }

    [Fact]
    public async Task Site_is_not_reachable_outside_the_PathBase()
    {
        var ct = TestContext.Current.CancellationToken;
        using var http = new HttpClient();
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await http.GetAsync(site.Origin + "/catalog.json", ct)).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.OK, (await http.GetAsync(site.Url("/catalog.json"), ct)).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await http.GetAsync(site.Url("/products/nope"), ct)).StatusCode);
    }

    // ---- no JavaScript ------------------------------------------------------------------------------------------------

    [Fact]
    public void Browsing_pages_are_complete_without_JavaScript()
    {
        Assert.Equal(6, Regex.Matches(_site.Html("/shop"), "data-product-card").Count);
        foreach (var a in Authored)
        {
            var html = _site.Html("/products/" + a.Slug);
            Assert.Contains(SiteData.Usd(a.PriceCents), html);
            Assert.Contains("<noscript>", html);
        }
        foreach (var r in new[] { "/cart", "/checkout" })
        {
            var html = _site.Html(r);
            Assert.Contains("<noscript>", html);
            Assert.Contains($"href=\"{PB}/shop\"", html); // the fallback still links to the shop
        }
    }

    [Fact]
    public void Cart_shell_never_bakes_in_prices_or_cart_contents()
    {
        var html = _site.Html("/cart");
        Assert.DoesNotContain("data-cart-line", html);
        Assert.DoesNotContain("Subtotal", html);
        Assert.Contains("data-cart-root", html);
    }

    [Fact]
    public void Not_found_page_links_back_into_the_shop()
    {
        Assert.Contains($"href=\"{PB}/shop\"", _site.Html("/404.html"));
    }
}
