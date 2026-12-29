namespace Bevel.Portfolio.Data;

[DataSource("Series", "./series.yaml", OrderBy = "Order asc")]
public sealed record ArtSeries(
    [Unique(IgnoreCase = true)] string Slug,
    string Title,
    string Years,
    int Order,
    string Summary);
