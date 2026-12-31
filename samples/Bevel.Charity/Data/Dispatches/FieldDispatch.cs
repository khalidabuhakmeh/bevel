namespace Bevel.Charity.Data;

[DataSource("Dispatches", "./dispatches.jsonl", OrderBy = "DateIso desc")]
public sealed record FieldDispatch(
    string DateIso,
    string Watershed,
    string Title,
    string Summary);
