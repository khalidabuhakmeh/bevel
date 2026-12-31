namespace Bevel.Charity.Data;

[DataSource("WorkParties", "./workparties.csv", OrderBy = "DateIso asc")]
public sealed record WorkParty(
    [Unique(IgnoreCase = true)] string Slug,
    string DateIso,
    string StartTime,
    string EndTime,
    string Title,
    string Watershed,
    string MeetingPoint,
    int SpotsOpen,
    string BringNote);
