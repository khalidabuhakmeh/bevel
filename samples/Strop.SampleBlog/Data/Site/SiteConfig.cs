namespace Strop.SampleBlog.Data;

[StropDataSource("Site", "./site.yaml", Order = 1)]
public sealed record SiteConfig(
    string Title,
    string Subtitle,
    string Description,
    string BaseUrl,
    string Copyright,
    string AccentColor);
