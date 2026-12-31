namespace Bevel.Conference.Data;

[DataSource("Site", "./site.yaml")]
public sealed record SiteConfig(
    string Title,
    string Tagline,
    string Description,
    string City,
    string TimeZone);
