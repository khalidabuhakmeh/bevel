namespace Bevel.Portfolio.Data;

[DataSource("Exhibitions", "./exhibitions.csv", OrderBy = "Year desc, Title asc")]
public sealed record Exhibition(
    string Title,
    string Venue,
    string City,
    int Year,
    string Kind,
    string Note);
