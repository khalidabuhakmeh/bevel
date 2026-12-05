namespace Bevel.Ecommerce.Data;

#region category-record
// Markdown + front matter. Slug comes from the file name; products point at it with `categoryId`.
[DataSource("Categories", "./*.md", OrderBy = "Order, Title")]
public sealed record Category(
    [Unique(IgnoreCase = true)] string Slug,
    string Title,
    string Summary,
    int Order,
    string Image,
    string ImageAlt,
    string RawMarkdown);
#endregion category-record
