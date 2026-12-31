using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Announcement.Services;

/// <summary>Custom Bevel dev-tools panel (Development only) displaying the weekend schedule.</summary>
public sealed class WeddingDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "wedding.weekend";
    public string Title => "Weekend";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Schedule.Select(item => (IReadOnlyList<DevToolsCell>)
        [
            DevToolsCell.Plain(item.Day),
            DevToolsCell.Mono(item.Time),
            DevToolsCell.Plain(item.Title),
            DevToolsCell.Plain(item.Location)
        ]).ToList();

        var table = new DevToolsTableBlock(["Day", "Time", "Event", "Location"], rows, "Schedule");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"{data.Summary.EventCount} events · {data.Summary.LodgingOptions} inns · {data.Summary.StoryCount} story chapters",
            table));
    }
}
