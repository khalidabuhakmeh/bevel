namespace Bevel.Fundraiser.Data;

[DataSource("Budget", "./budget.csv", OrderBy = "Order asc")]
public sealed record BudgetLine(
    int Order,
    string Category,
    int AmountDollars,
    string Notes);
