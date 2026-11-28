namespace Bevel.SampleBlog.Data;

[DataSource("Site", "./site.yaml", LoadOrder = 1)]
public sealed record SiteConfig(
    string Title,
    string Subtitle,
    string Description,
    string BaseUrl,
    string Copyright,
    string AccentColor);
