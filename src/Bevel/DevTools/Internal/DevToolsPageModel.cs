namespace Bevel;

/// <summary>One panel as the <c>/_bevel</c> page shows it (already sanitized by the runner).</summary>
internal sealed record DevToolsPanelView(
    string Id,
    string Title,
    DevToolsPanelStatus Status,
    DevToolsFreshness Freshness,
    DateTimeOffset? AsOf,
    string? Summary,
    int? Count,
    IReadOnlyList<DevToolsBlock> Blocks);

/// <summary>Everything the page component renders. Strings are plain data; the Razor component encodes them.</summary>
internal sealed record DevToolsPageModel(
    string Environment,
    string BasePath,
    string? BuildLine,
    string Heading,
    string? Path,
    string? Note,
    DevToolsBlock? RouteBlock,
    IReadOnlyList<DevToolsPanelView> Panels,
    string SiteRoot = "/");

/// <summary>Builds <see cref="DevToolsPageModel" />s from panel runs.</summary>
internal static class DevToolsPageModelBuilder
{
    public static DevToolsPanelView View(DevToolsPanelRun r)
    {
        string title;
        try
        {
            title = DevToolsText.Safe(r.Panel.Title, 120);
        }
        catch
        {
            title = r.Panel.Id;
        }

        return new DevToolsPanelView(r.Panel.Id, title, r.Result.Status, r.Result.Freshness, r.Result.AsOf,
            r.Result.Summary, r.Result.Count, r.Result.Blocks);
    }

    public static string? BuildLine(IEnumerable<DevToolsPanelRun> runs)
    {
        return runs.FirstOrDefault(static r => r.Panel.Id == "bevel.build")?.Result.Summary;
    }

    public static DevToolsBlock? RouteBlock(DevToolsRouteSummary? route)
    {
        if (route is null) return null;
        var rows = new List<DevToolsKeyValueRow>
        {
            new("Path", route.Path),
            new("Kind", route.IsPage ? "page" : "handler"),
            new("Exported", route.IsExported ? "yes" : "no")
        };
        if (route.ContentType is not null) rows.Add(new("Content type", route.ContentType));
        if (route.PageType is not null) rows.Add(new("Component", route.PageType));
        if (route.ItemType is not null) rows.Add(new("Item type", route.ItemType));
        return new DevToolsKeyValueBlock(rows);
    }
}
