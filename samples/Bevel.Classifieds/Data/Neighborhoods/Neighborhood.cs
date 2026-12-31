namespace Bevel.Classifieds.Data;

[DataSource("Neighborhoods", "./neighborhoods.csv", OrderBy = "Name asc")]
public sealed record Neighborhood(
    [Unique(IgnoreCase = true)] string Slug,
    string Name,
    string Quadrant,
    int Zip,
    string SafeExchangeSpot);
