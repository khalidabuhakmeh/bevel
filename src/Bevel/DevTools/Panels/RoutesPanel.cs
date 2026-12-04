using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>
///     <c>bevel.routes</c>: the concrete routes. Allowlist (R6): path, pattern, kind, component and item <em>type
///     names</em>, source, exported flag, content type and a site-relative link. Item payloads are never read into the
///     output.
/// </summary>
internal sealed class RoutesPanel(DevToolsRunner runner, IOptions<BevelOptions> options) : IBevelDevToolsPanel
{
    internal const int MaxRows = DevToolsRouteSnapshot.MaxRows;

    public string Id => "bevel.routes";
    public string Title => "Routes";
    public int Order => 10;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Both;

    public async ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        // Shared, memoized snapshot (D3); at most MaxRows rows, never expanded per request.
        var snapshot = await runner.Routes.GetAsync(cancellationToken);
        var rows = snapshot.Rows;
        var pathBase = options.Value.PathBase;

        if (context.PagePath is not null)
        {
            if (context.Route is null) return DevToolsPanelResult.Unavailable("Not a Bevel route.");
            // The row the matcher chose (its path and exported flag), not a first-match re-search: an excluded and an
            // exported registration may share a path and the matcher prefers the exported one.
            var routePath = Trim(context.Route.Path);
            var hit = rows.FirstOrDefault(r => r.IsExported == context.Route.IsExported &&
                                               string.Equals(Trim(r.Path), routePath, StringComparison.OrdinalIgnoreCase));
            if (hit is null) return DevToolsPanelResult.Unavailable("Not a Bevel route.");
            return new DevToolsPanelResult
            {
                Summary = hit.IsExported ? "included" : "excluded",
                Blocks =
                [
                    new DevToolsKeyValueBlock(
                    [
                        new DevToolsKeyValueRow("Path", hit.Path, Href(pathBase, hit.Path)),
                        new DevToolsKeyValueRow("Pattern", hit.Pattern),
                        new DevToolsKeyValueRow("Kind", hit.IsPage ? "page" : "file"),
                        new DevToolsKeyValueRow("Component", hit.ComponentName ?? "(handler)"),
                        new DevToolsKeyValueRow("Item type", hit.ItemTypeName ?? "-"),
                        new DevToolsKeyValueRow("Source", hit.Source),
                        new DevToolsKeyValueRow("Content type", hit.ContentType ?? "-"),
                        new DevToolsKeyValueRow("Static export", hit.IsExported ? "included" : "excluded")
                    ])
                ]
            };
        }

        var shown = rows.Select(r => (IReadOnlyList<DevToolsCell>)
        [
            Href(pathBase, r.Path) is { } href ? DevToolsCell.Link(r.Path, href) : DevToolsCell.Mono(r.Path),
            DevToolsCell.Mono(r.Pattern),
            DevToolsCell.Plain(r.ComponentName ?? "(handler)"),
            DevToolsCell.Plain(r.ItemTypeName ?? ""),
            DevToolsCell.Plain(r.Source),
            DevToolsCell.Badge(r.IsExported ? "included" : "excluded", r.IsExported ? DevToolsTone.Success : DevToolsTone.Warning)
        ]).ToList();
        var blocks = new List<DevToolsBlock>
        {
            new DevToolsTableBlock(["Path", "Template", "Component", "Item", "Source", "Static export"], shown)
        };
        blocks.Add(new DevToolsTextBlock(
            "Included routes are written by --bevel-build; excluded routes (ExcludeFromStaticExport()) are served only while the app runs."));
        if (snapshot.Truncated)
            blocks.Add(new DevToolsTextBlock($"Truncated: showing the first {MaxRows} routes (there are more)."));
        return new DevToolsPanelResult
        {
            Summary = snapshot.Truncated ? $"{MaxRows}+ routes" : $"{rows.Count} routes", Count = rows.Count, Blocks = blocks
        };
    }

    private static string Trim(string path) => path.Length > 1 ? path.TrimEnd('/') : path;

    private static string? Href(string pathBase, string path)
    {
        var p = path.StartsWith('/') ? path : "/" + path;
        return DevToolsUrl.SanitizePath((pathBase ?? "").TrimEnd('/') + p);
    }
}
