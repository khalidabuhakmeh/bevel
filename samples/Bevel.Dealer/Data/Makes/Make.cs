namespace Bevel.Dealer.Data;

[DataSource("Makes", "./makes.yaml", OrderBy = "Name")]
public sealed record Make(
    [Unique(IgnoreCase = true)] string Slug,
    string Name,
    string Country,
    int FoundedYear,
    string Summary);
