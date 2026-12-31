namespace Bevel.Charity.Data;

/// <summary>Summarizes the latest Form 990 allocation and five-year restoration totals.</summary>
[DependsOn("Financials", "Programs", "WorkParties")]
public sealed class ImpactTotalsLoader : IBevelDataLoader<ImpactTotals>
{
    public string Name => "Totals";

    public Task<ImpactTotals> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var financials = context.Get<IReadOnlyList<FinancialYear>>("Financials");
        var programs = context.Get<IReadOnlyList<RestorationProgram>>("Programs");
        var parties = context.Get<IReadOnlyList<WorkParty>>("WorkParties");

        var latest = financials.OrderByDescending(year => year.FiscalYear).First();

        var totals = new ImpactTotals(
            LatestFiscalYear: latest.FiscalYear,
            LatestRevenueDollars: latest.TotalRevenueDollars,
            LatestProgramPercent: latest.ProgramPercent,
            LatestAdminPercent: latest.AdminPercent,
            LatestFundraisingPercent: latest.FundraisingPercent,
            FiveYearAcresRestored: financials.Sum(year => year.AcresRestored),
            FiveYearTreesPlanted: financials.Sum(year => year.TreesPlanted),
            ProgramCount: programs.Count,
            UpcomingWorkParties: parties.Count);

        return Task.FromResult(totals);
    }
}
