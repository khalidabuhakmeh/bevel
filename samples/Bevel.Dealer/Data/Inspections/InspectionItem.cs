namespace Bevel.Dealer.Data;

[DataSource("Inspections", "./inspections.csv", OrderBy = "VehicleSlug, Order")]
public sealed record InspectionItem(
    string VehicleSlug,
    string Category,
    int Score,
    int MaxScore,
    string Status,
    string Notes,
    int Order);
