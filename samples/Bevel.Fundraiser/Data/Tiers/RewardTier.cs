namespace Bevel.Fundraiser.Data;

[DataSource("Tiers", "./tiers.yaml", OrderBy = "AmountDollars asc")]
public sealed record RewardTier(
    [Unique(IgnoreCase = true)] string Slug,
    string Title,
    int AmountDollars,
    int Limit,
    string DeliveryMonth,
    IReadOnlyList<string> Includes);
