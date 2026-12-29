namespace Bevel.Portfolio.Data;

public sealed record PortfolioStats(
    int TotalWorks,
    int AvailableWorks,
    int SeriesCount,
    int ExhibitionCount,
    int MediumCount);
