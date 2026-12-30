using Bevel.Markdown;

namespace Bevel.Portfolio.Data;

/// <summary>Groups artwork years into exhibition periods with sort-friendly keys.</summary>
public sealed class PeriodGrouper : IGrouper<int, string>
{
    public IEnumerable<GroupKey<string>> GetGroups(int year)
    {
        if (year >= 2025)
            yield return new GroupKey<string>("01-2025-2026", "2025–2026", "2025-2026");
        else if (year >= 2023)
            yield return new GroupKey<string>("02-2023-2024", "2023–2024", "2023-2024");
        else
            yield return new GroupKey<string>("03-2020-2022", "2020–2022", "2020-2022");
    }
}

/// <summary>Fails the build if an artwork year is out of range or its photo is missing on disk.</summary>
public sealed class ValidateWork(IHostEnvironment env) : IProcessor<Artwork>
{
    public ProcessResult<Artwork> Process(Artwork artwork)
    {
        if (artwork.Year is < 1990 or > 2027)
            throw new InvalidOperationException($"Artwork '{artwork.Slug}': invalid year {artwork.Year}.");
        var imagePath = Path.Combine(env.ContentRootPath, "wwwroot", artwork.Image.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(imagePath))
            throw new InvalidOperationException($"Artwork '{artwork.Slug}': missing image '{imagePath}'.");
        return artwork;
    }
}

// Markdown + front matter. Series resolves by Slug; PeriodGrouper and Mediums drive archive pages.
[DataSource("Works", "./*.md", OrderBy = "Featured desc, Year desc, CatalogNumber asc")]
[Process<ValidateWork>]
public sealed record Artwork(
    [Unique(IgnoreCase = true)] string Slug,
    [Unique(IgnoreCase = true)] string CatalogNumber,
    string Title,
    [GroupBy<PeriodGrouper>("Periods", OrderBy = "Value asc")] int Year,
    [Reference("Series", Key = "Slug")] ArtSeries Series,
    [GroupBy("Mediums")] string Medium,
    string Dimensions,
    string Edition,
    [GroupByFlag("Availability", "Available", "Private Collection")] bool Available,
    string PriceDisplay,
    string Aspect,
    bool Featured,
    string Summary,
    string Provenance,
    string RawMarkdown,
    [Process<ExcerptProcessor>(nameof(RawMarkdown))] string Excerpt = "")
{
    public string Image => $"/img/works/{Slug}.jpg";
}
