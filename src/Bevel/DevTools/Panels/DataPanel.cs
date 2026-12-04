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
        if (s.DataStepDuration is { } d)
            blocks.Add(new DevToolsKeyValueBlock(
            [
                new DevToolsKeyValueRow("Data step", BevelStats.FormatTime(d)),
                new DevToolsKeyValueRow("Built for", DevToolsText.Safe(s.Environment ?? "-"))
            ]));
        blocks.Add(new DevToolsTableBlock(
            ["Dataset", "Kind", "Items", "Files", "Removed", "Load ms", "Processor ms"],
            s.Datasets.Select(static x => (IReadOnlyList<DevToolsCell>)
            [
                DevToolsCell.Mono(x.Name), DevToolsCell.Plain(x.Kind), DevToolsCell.Plain(x.Items.ToString()),
                DevToolsCell.Plain(x.Files.ToString()), DevToolsCell.Plain((x.Removed?.Values.Sum() ?? 0).ToString()),
                DevToolsCell.Plain(((long)x.LoadTime.TotalMilliseconds).ToString()),
                DevToolsCell.Plain(((long)x.ProcessorTime.TotalMilliseconds).ToString())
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
