using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Charity.Services;

public sealed class CharityDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "charity.transparency";
    public string Title => "Impact";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Financials.Select(f => (IReadOnlyList<DevToolsCell>)
        [
            DevToolsCell.Mono($"FY{f.FiscalYear}"),
            DevToolsCell.Mono($"${f.TotalRevenueDollars:N0}"),
            DevToolsCell.Mono($"{f.ProgramPercent}%"),
            DevToolsCell.Plain($"{f.AcresRestored} ac"),
            DevToolsCell.Plain($"{f.TreesPlanted:N0} trees")
        ]).ToList();

        var table = new DevToolsTableBlock(["Year", "Revenue", "Program %", "Acres", "Trees"], rows, "Form 990 history");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"FY{data.Totals.LatestFiscalYear}: {data.Totals.LatestProgramPercent}% to restoration & science · {data.Totals.ProgramCount} programs",
            table));
    }
}
