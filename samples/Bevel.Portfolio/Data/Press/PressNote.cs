namespace Bevel.Portfolio.Data;

[DataSource("Press", "./press.jsonl", OrderBy = "Year desc")]
public sealed record PressNote(
    string Publication,
    string Title,
    string Author,
    int Year,
    string Excerpt);
