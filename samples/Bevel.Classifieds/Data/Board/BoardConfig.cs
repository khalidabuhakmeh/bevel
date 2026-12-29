namespace Bevel.Classifieds.Data;

[DataSource("Board", "./board.toml")]
public sealed record BoardConfig(
    string Name,
    string ShortName,
    string City,
    string Subtitle,
    string PostEmail,
    string ModerationNote,
    string Disclaimer);
