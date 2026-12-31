namespace Bevel.Band.Data;

[DataSource("Press", "./press.jsonl")]
public sealed record PressQuote(
    string Publication,
    string Quote,
    string Rating,
    int Year);
