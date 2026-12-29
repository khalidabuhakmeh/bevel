using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Announcement.Services;

public sealed class WeddingDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "wedding.weekend";
    public string Title => "Weekend";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Schedule.Select(s => (IReadOnlyList<DevToolsCell>)
        [
            DevToolsCell.Plain(s.Day),
            DevToolsCell.Mono(s.Time),
            DevToolsCell.Plain(s.Title),
            DevToolsCell.Plain(s.Location)
        ]).ToList();

        var table = new DevToolsTableBlock(["Day", "Time", "Event", "Location"], rows, "Schedule");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"{data.Summary.EventCount} events · {data.Summary.LodgingOptions} inns · {data.Summary.StoryCount} story chapters",
            table));
    }
}
