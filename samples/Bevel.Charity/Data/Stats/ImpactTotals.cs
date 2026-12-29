namespace Bevel.Charity.Data;

public sealed record ImpactTotals(
    int LatestFiscalYear,
    int LatestRevenueDollars,
    int LatestProgramPercent,
    int LatestAdminPercent,
    int LatestFundraisingPercent,
    int FiveYearAcresRestored,
    int FiveYearTreesPlanted,
    int ProgramCount,
    int UpcomingWorkParties);
