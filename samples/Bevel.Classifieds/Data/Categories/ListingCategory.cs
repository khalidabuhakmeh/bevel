namespace Bevel.Classifieds.Data;

[DataSource("Categories", "./categories.yaml", OrderBy = "Name asc")]
public sealed record ListingCategory(
    [Unique(IgnoreCase = true)] string Slug,
    string Name,
    string Description);
