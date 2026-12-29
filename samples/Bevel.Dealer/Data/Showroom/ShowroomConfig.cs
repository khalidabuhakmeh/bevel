namespace Bevel.Dealer.Data;

[DataSource("Showroom", "./showroom.toml")]
public sealed record ShowroomConfig(
    string Name,
    string Tagline,
    string Summary,
    string City,
    string Address,
    string Hours,
    string Phone,
    string Email,
    double AprPercent,
    int DefaultDownPercent,
    int TermMonths,
    string Disclaimer);
