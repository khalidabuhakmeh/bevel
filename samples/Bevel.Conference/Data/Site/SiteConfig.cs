namespace Bevel.Conference.Data;

#region site-record
[DataSource("Site", "./site.yaml")]
public sealed record SiteConfig(
    string Title,
    string Tagline,
    string Description,
    string City,
    string TimeZone);
#endregion site-record
