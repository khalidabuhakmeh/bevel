using Bevel.Markdown;

namespace Bevel.Charity.Data;

// Markdown + front matter. Feeds /programs/{Slug}, syndication feeds, and social cards.
[DataSource("Programs", "./*.md", OrderBy = "Order asc")]
[Process<ValidateProgram>]
public sealed record RestorationProgram(
    [Unique(IgnoreCase = true)] string Slug,
    int Order,
    string Title,
    [GroupBy("Regions")] string Region,
    string Status,
    int AcresTarget,
    int AnnualBudgetDollars,
    DateOnly UpdatedDate,
    string Summary,
    string PhotoCredit,
    string RawMarkdown,
    [Process<ExcerptProcessor>(nameof(RawMarkdown))] string Excerpt = "")
{
    public string Image => $"/img/programs/{Slug}.jpg";
    /// <summary>Social cards resolve backgrounds relative to wwwroot, without a leading slash.</summary>
    public string CardBackground => $"img/programs/{Slug}.jpg";
}
