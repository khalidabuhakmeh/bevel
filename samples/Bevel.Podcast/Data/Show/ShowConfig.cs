namespace Bevel.Podcast.Data;

[DataSource("Show", "./show.toml")]
public sealed record ShowConfig(
    string Title,
    string Tagline,
    string Description,
    string Cadence,
    string Language,
    string Email,
    string CoverImage,
    string CoverAlt,
    IReadOnlyList<HostInfo> Hosts,
    IReadOnlyList<SubscribeLink> SubscribeLinks,
    string Disclaimer);

public sealed record HostInfo(string Name, string Role, string Bio, string Handle);

public sealed record SubscribeLink(string Label, string Url);
