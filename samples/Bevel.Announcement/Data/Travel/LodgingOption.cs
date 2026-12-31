namespace Bevel.Announcement.Data;

[DataSource("Lodging", "./lodging.toml")]
public sealed record LodgingFile(IReadOnlyList<LodgingOption> Items);

public sealed record LodgingOption(
    string Name,
    string Distance,
    string RateRange,
    string GroupCode,
    string BookingNote);
