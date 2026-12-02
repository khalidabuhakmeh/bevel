namespace Bevel.Conference.Data;

#region sponsor-record
// CSV: each row is one Sponsor. Bevel.Formats reads the file, and the empty Booth cell becomes null.
[DataSource("Sponsors", "./sponsors.csv", OrderBy = "Name")]
public sealed record Sponsor(string Name, string Tier, string Url, int? Booth = null);
#endregion sponsor-record
