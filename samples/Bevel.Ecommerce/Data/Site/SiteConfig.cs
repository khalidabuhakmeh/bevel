namespace Bevel.Ecommerce.Data;

[DataSource("Site", "./site.yaml")]
public sealed record SiteConfig(
    string Title,
    string Tagline,
    string Description,
    string BaseUrl,
    string Disclaimer,
    string Copyright);
