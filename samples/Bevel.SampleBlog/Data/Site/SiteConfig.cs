namespace Bevel.SampleBlog.Data;

[DataSource("Site", "./site.yaml")]
public sealed record SiteConfig(
    string Title,
    string Subtitle,
    string Description,
    string BaseUrl,
    string Copyright);
