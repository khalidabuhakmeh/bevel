namespace Bevel.Conference.Data;

#region speakers-record
[DataSource("Speakers", "./speakers.yaml", OrderBy = "Name")]
public sealed record Speaker(
    [Unique(IgnoreCase = true)] string Id,
    string Name,
    string Role,
    string Bio,
    string Handle);
#endregion speakers-record
