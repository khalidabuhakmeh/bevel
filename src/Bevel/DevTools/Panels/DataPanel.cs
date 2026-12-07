namespace Bevel;

/// <summary>
///     <c>bevel.data</c>: datasets and data-step warnings from the build-time stats embedded in the data assembly.
///     Uses <see cref="BevelStatsProvider" /> (parses the embedded snapshot; it never re-runs the data step).
/// </summary>
internal sealed class DataPanel(BevelStatsProvider stats) : IBevelDevToolsPanel
{
    public string Id => "bevel.data";
    public string Title => "Data";
    public int Order => 20;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public async ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        return Build(await stats.GetAsync(cancellationToken));
    }

    internal static DevToolsPanelResult Build(BevelStats s)
    {
        var blocks = new List<DevToolsBlock>();
        // Timings come from the sidecar next to the app and may be unknown; the environment is always compiled in.
        var rows = new List<DevToolsKeyValueRow>();
        if (s.DataStepDuration is { } d) rows.Add(new DevToolsKeyValueRow("Data step", BevelStats.FormatTime(d)));
        if (s.DataStepDuration is not null || s.Environment is not null)
            rows.Add(new DevToolsKeyValueRow("Built for", DevToolsText.Safe(s.Environment ?? "-")));
        if (rows.Count > 0) blocks.Add(new DevToolsKeyValueBlock(rows));
        // Per-dataset times are unknown exactly when the data step time is (no timings sidecar): show "-", not a measured 0.
        var timed = s.DataStepDuration is not null;
        blocks.Add(new DevToolsTableBlock(
            ["Dataset", "Kind", "Items", "Files", "Removed", "Load ms", "Processor ms"],
            s.Datasets.Select(x => (IReadOnlyList<DevToolsCell>)
            [
                DevToolsCell.Mono(x.Name), DevToolsCell.Plain(x.Kind), DevToolsCell.Plain(x.Items.ToString()),
                DevToolsCell.Plain(x.Files.ToString()), DevToolsCell.Plain((x.Removed?.Values.Sum() ?? 0).ToString()),
                DevToolsCell.Plain(timed ? ((long)x.LoadTime.TotalMilliseconds).ToString() : "-"),
                DevToolsCell.Plain(timed ? ((long)x.ProcessorTime.TotalMilliseconds).ToString() : "-")
            ]).ToList()));
        if (s.Warnings.Count > 0)
            blocks.Add(new DevToolsTableBlock(["Code", "Message"],
                s.Warnings.Select(static w => (IReadOnlyList<DevToolsCell>)
                    [DevToolsCell.Badge(w.Code, DevToolsTone.Warning), DevToolsCell.Plain(w.Message)]).ToList(),
                "Warnings"));
        return new DevToolsPanelResult
        {
            Status = s.Warnings.Count > 0 ? DevToolsPanelStatus.Warning : DevToolsPanelStatus.Ok,
            Summary = s.Warnings.Count > 0 ? $"{s.Warnings.Count} warnings" : $"{s.Datasets.Count} datasets",
            Count = s.Warnings.Count, Blocks = blocks
        };
    }
}
