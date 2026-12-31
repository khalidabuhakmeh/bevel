namespace Bevel.Charity.Data;

[DataSource("Financials", "./annual-report.csv", OrderBy = "FiscalYear desc")]
public sealed record FinancialYear(
    int FiscalYear,
    int TotalRevenueDollars,
    int RestorationDollars,
    int ScienceDollars,
    int AdministrationDollars,
    int FundraisingDollars,
    int AcresRestored,
    int TreesPlanted)
{
    public int ProgramDollars => RestorationDollars + ScienceDollars;
    public int ProgramPercent => TotalRevenueDollars > 0 ? (int)Math.Round(ProgramDollars * 100.0 / TotalRevenueDollars) : 0;
    public int AdminPercent => TotalRevenueDollars > 0 ? (int)Math.Round(AdministrationDollars * 100.0 / TotalRevenueDollars) : 0;
    public int FundraisingPercent => TotalRevenueDollars > 0 ? (int)Math.Round(FundraisingDollars * 100.0 / TotalRevenueDollars) : 0;
}
