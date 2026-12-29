namespace Bevel.Fundraiser.Data;

[DataSource("Backers", "./backers.csv", OrderBy = "DateIso desc, AmountDollars desc")]
public sealed record BackerPledge(
    [Unique(IgnoreCase = true)] string Id,
    string Name,
    int AmountDollars,
    string DateIso,
    string Note,
    string? TierSlug = null);
