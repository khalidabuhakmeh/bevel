using Microsoft.Extensions.DependencyInjection;

namespace Bevel;

/// <summary>
///     <c>bevel.diagnostics</c>: data-step warnings plus the status of every other panel. It does not run panels itself:
///     <see cref="DevToolsRunner" /> runs the other panels first (under the shared concurrency limits) and passes their
///     results in, so no slot is held while waiting for another slot and nothing is computed twice.
/// </summary>
internal sealed class DiagnosticsPanel(DevToolsRunner runner, BevelStatsProvider stats) : IBevelDevToolsPanel
{
    public const string PanelId = "bevel.diagnostics";
    public string Id => PanelId;
    public string Title => "Diagnostics";
    public int Order => 90;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Both;

    public async ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var site = context.PagePath is null;
        // The runner already ran the other panels (under the shared limits) and hands their results over.
        var run = new { Panels = runner.SiblingResults(context.Services) };

        var blocks = new List<DevToolsBlock>();
        var warnings = site ? (await stats.GetAsync(cancellationToken)).Warnings : [];
        if (warnings.Count > 0)
            blocks.Add(new DevToolsTableBlock(["Code", "Message"],
                warnings.Select(static w => (IReadOnlyList<DevToolsCell>)
                    [DevToolsCell.Badge(w.Code, DevToolsTone.Warning), DevToolsCell.Plain(w.Message)]).ToList(),
                "Data warnings"));
        blocks.Add(new DevToolsTableBlock(["Panel", "Status", "Summary"],
            run.Panels.Select(static r => (IReadOnlyList<DevToolsCell>)
            [
                DevToolsCell.Mono(r.Panel.Id),
                DevToolsCell.Badge(r.Result.Status.ToString(), ToTone(r.Result.Status)),
                DevToolsCell.Plain(r.Result.Summary ?? "")
            ]).ToList(), "Panels"));

        var errors = run.Panels.Count(static r => r.Result.Status == DevToolsPanelStatus.Error);
        var issues = errors + warnings.Count;
        return new DevToolsPanelResult
        {
            Status = errors > 0 || warnings.Count > 0 ? DevToolsPanelStatus.Warning : DevToolsPanelStatus.Ok,
            Summary = issues == 0 ? "all good" : $"{issues} issue{(issues == 1 ? "" : "s")}", Count = issues,
            Blocks = blocks
        };
    }

    private static DevToolsTone ToTone(DevToolsPanelStatus s) => s switch
    {
        DevToolsPanelStatus.Ok => DevToolsTone.Success,
        DevToolsPanelStatus.Info => DevToolsTone.Info,
        DevToolsPanelStatus.Warning => DevToolsTone.Warning,
        DevToolsPanelStatus.Error => DevToolsTone.Error,
        _ => DevToolsTone.Neutral
    };
}
