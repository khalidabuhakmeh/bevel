namespace Bevel.Band.Data;

[DataSource("Band", "./band.toml")]
public sealed record BandProfile(
    string Name,
    string Origin,
    string Genre,
    string Tagline,
    string ShortBio,
    string Label,
    string BookingEmail,
    string PressEmail,
    string Disclaimer,
    IReadOnlyList<BandMember> Members);

public sealed record BandMember(string Name, string Instrument);
