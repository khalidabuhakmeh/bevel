namespace BevelSite.Data.Site;

[DataSource("Site", "./site.json")]
public sealed record SiteInfo(string Title, string Description);
