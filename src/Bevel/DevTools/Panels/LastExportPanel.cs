using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bevel;

/// <summary><c>bevel.export</c>: the summary the last export left in <c>obj/bevel/last-export.json</c>.</summary>
internal sealed class LastExportPanel(IHostEnvironment environment) : IBevelDevToolsPanel
{
    private const long MaxBytes = 64 * 1024;

    public string Id => "bevel.export";
    public string Title => "Last export";
    public int Order => 40;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public async ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        const string none = "No export yet. Run `dotnet run -- --bevel-build`.";
        var path = Path.Combine(environment.ContentRootPath, "obj", "bevel", LastExportSummaryStep.FileName);
        var info = new FileInfo(path);
        if (!info.Exists) return DevToolsPanelResult.Unavailable(none);
        if (LastExportSummaryStep.IsLink(info) || info.Length > MaxBytes)
            return DevToolsPanelResult.Unavailable("The last export summary could not be read.");

        LastExportSummary? s;
        try
        {
            await using var stream = info.OpenRead();
            s = await JsonSerializer.DeserializeAsync<LastExportSummary>(stream, LastExportSummaryStep.Json,
                cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return DevToolsPanelResult.Unavailable("The last export summary could not be read.");
        }

        if (s is null) return DevToolsPanelResult.Unavailable("The last export summary could not be read.");
        return Build(s, context.Services.GetService<BevelBuildInfo>()?.Git.ShortHash);
    }

    internal static DevToolsPanelResult Build(LastExportSummary s, string? currentHash)
    {
        var stale = !string.IsNullOrEmpty(s.GitShortHash) && !string.IsNullOrEmpty(currentHash) &&
                    !string.Equals(s.GitShortHash, currentHash, StringComparison.OrdinalIgnoreCase);
        // The persisted path must be relative and inside the content root; anything else is dropped.
        var output = s.OutputDirectory is { Length: > 0 } o && !Path.IsPathRooted(o) &&
                     !o.Split('/', '\\').Contains("..")
            ? o
            : null;
        var rows = new List<DevToolsKeyValueRow>
        {
            new("Finished", s.FinishedAt.ToString("u")),
            new("Written", s.Written.ToString()),
            new("Unchanged", s.Unchanged.ToString()),
            new("Deleted", s.Deleted.ToString()),
            new("Total size", BevelStats.FormatSize(s.TotalBytes)),
            new("Routes", s.RouteCount.ToString()),
            new("Warnings", s.WarningsCount.ToString())
        };
        if (s.DurationMs is { } ms) rows.Add(new DevToolsKeyValueRow("Duration", $"{ms} ms"));
        if (output is not null) rows.Add(new DevToolsKeyValueRow("Output", output));
        if (!string.IsNullOrEmpty(s.GitShortHash)) rows.Add(new DevToolsKeyValueRow("Commit", s.GitShortHash));

        var blocks = new List<DevToolsBlock>();
        if (stale)
            blocks.Add(new DevToolsBadgeListBlock([new DevToolsBadge("stale", DevToolsTone.Warning)]));
        blocks.Add(new DevToolsKeyValueBlock(rows));
        return new DevToolsPanelResult
        {
            Status = stale ? DevToolsPanelStatus.Warning : DevToolsPanelStatus.Ok,
            Freshness = DevToolsFreshness.LastExport, AsOf = s.FinishedAt,
            Summary = $"{s.Written} written{(stale ? " · stale" : "")}", Blocks = blocks
        };
    }
}
