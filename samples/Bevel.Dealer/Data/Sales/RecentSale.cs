namespace Bevel.Dealer.Data;

[DataSource("RecentSales", "./recent-sales.jsonl", OrderBy = "SoldMonth desc")]
public sealed record RecentSale(
    string Vehicle,
    string SoldMonth,
    string City,
    string Summary);
