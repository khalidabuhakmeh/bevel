namespace Bevel.Podcast.Data;

[DataSource("Sponsors", "./sponsors.csv", OrderBy = "Order")]
public sealed record Sponsor(
    string Name,
    string Tagline,
    string Code,
    string Url,
    int Order);
