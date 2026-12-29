namespace Bevel.Resume.Data;

[DataSource("Endorsements", "./endorsements.toml")]
public sealed record EndorsementFile(IReadOnlyList<Endorsement> Items);

public sealed record Endorsement(string Quote, string Name, string Role, string Company);
