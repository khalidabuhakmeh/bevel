using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Charity.Services;

/// <summary>Custom Bevel dev-tools panel (Development only) summarizing Form 990 history.</summary>
public sealed class CharityDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "charity.transparency";
    public string Title => "Impact";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Financials.Select(year => (IReadOnlyList<DevToolsCell>)
        [
            DevToolsCell.Mono($"FY{year.FiscalYear}"),
            DevToolsCell.Mono($"${year.TotalRevenueDollars:N0}"),
            DevToolsCell.Mono($"{year.ProgramPercent}%"),
            DevToolsCell.Plain($"{year.AcresRestored} ac"),
            DevToolsCell.Plain($"{year.TreesPlanted:N0} trees")
        ]).ToList();

        var table = new DevToolsTableBlock(["Year", "Revenue", "Program %", "Acres", "Trees"], rows, "Form 990 history");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"FY{data.Totals.LatestFiscalYear}: {data.Totals.LatestProgramPercent}% to restoration & science · {data.Totals.ProgramCount} programs",
            table));
    }
}
