namespace Bevel.Podcast.Data;

[DataSource("Guests", "./guests.yaml", OrderBy = "Name")]
public sealed record Guest(
    [Unique(IgnoreCase = true)] string Id,
    string Name,
    string Role,
    string Company,
    string Bio,
    string Handle,
    string Website);
