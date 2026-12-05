using Bevel.Markdown;

namespace Bevel.Ecommerce.Data;

#region product-record
// Markdown + front matter is the ONLY source of names, prices, images, descriptions, categories and availability.
// Slug comes from the file name. `categoryId: softgels` resolves to the Category instance (Key = Slug).
[DataSource("Products", "./*.md", OrderBy = "Order, Title")]
[Process<ValidateProduct>]
public sealed record Product(
    [Unique(IgnoreCase = true)] string Slug,
    [Unique(IgnoreCase = true)] string Sku,
    string Title,
    string Summary,
    int PriceCents,
    [Reference("Categories", Key = "Slug")] Category Category,
    [GroupByFlag("Availability", "In stock", "Sold out")] bool Available,
    string Image,
    string ImageAlt,
    string Size,
    int Order,
    string RawMarkdown,
    [Process<ExcerptProcessor>(nameof(RawMarkdown))] string Excerpt = "",
    bool Featured = false,
    string Currency = "USD")
{
    /// <summary>Site path of the photo. Shared by &lt;BevelImage&gt;, Markdown and the social card background.</summary>
    public string ImagePath => "/img/products/" + Image;

    /// <summary>Social cards resolve backgrounds relative to wwwroot, without a leading slash.</summary>
    public string CardBackground => "img/products/" + Image;
}
#endregion product-record
