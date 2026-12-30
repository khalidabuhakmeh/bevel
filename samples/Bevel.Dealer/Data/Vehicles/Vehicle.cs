using Bevel.Markdown;

namespace Bevel.Dealer.Data;

// Markdown + front matter. Make resolves by Slug; EraGrouper and PriceBandGrouper drive facet pages.
[DataSource("Vehicles", "./*.md", OrderBy = "Featured desc, PriceDollars desc")]
[Process<ValidateVehicle>]
public sealed record Vehicle(
    [Unique(IgnoreCase = true)] string Slug,
    [Unique(IgnoreCase = true)] string StockNumber,
    [GroupBy<EraGrouper>("Eras", OrderBy = "Value asc")] int Year,
    [Reference("Makes", Key = "Slug")] Make Make,
    string Model,
    string Trim,
    [GroupBy("BodyStyles")] string BodyStyle,
    [GroupBy<PriceBandGrouper>("PriceBands", OrderBy = "Value asc")] int PriceDollars,
    int Mileage,
    string Engine,
    string Transmission,
    string Drivetrain,
    string ExteriorColor,
    string InteriorColor,
    string VinMasked,
    [GroupByFlag("Availability", "Available", "Sold")] bool Available,
    bool Featured,
    string Summary,
    IReadOnlyList<string> Highlights,
    string RawMarkdown,
    [Process<ExcerptProcessor>(nameof(RawMarkdown))] string Excerpt = "")
{
    public string FullTitle => $"{Year} {Make.Name} {Model}";
    public string Image => $"/img/vehicles/{Slug}.jpg";
    /// <summary>Social cards resolve backgrounds relative to wwwroot, without a leading slash.</summary>
    public string CardBackground => $"img/vehicles/{Slug}.jpg";
}
