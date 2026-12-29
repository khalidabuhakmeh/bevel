namespace Bevel.Marketing.Data;

[DataSource("Plans", "./plans.yaml", OrderBy = "Order asc")]
public sealed record PricingPlan(
    [Unique(IgnoreCase = true)] string Slug,
    int Order,
    string Name,
    string Summary,
    int MonthlyDollars,
    int AnnualDollars,
    string PriceUnit,
    bool PerSeat,
    bool Recommended,
    string CtaLabel,
    string Retention,
    string Rollback,
    string Support,
    bool SsoIncluded,
    bool AuditLog,
    IReadOnlyList<string> Highlights);
