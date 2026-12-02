namespace Bevel.Conference.Data;

#region venue-record
// TOML: a file is one object. Date-times arrive as ISO text, so DoorsOpen binds to a string.
[DataSource("Venue", "./venue.toml")]
public sealed record Venue(
    string Name,
    string Address,
    string DoorsOpen,
    IReadOnlyList<string> Transit);
#endregion venue-record
