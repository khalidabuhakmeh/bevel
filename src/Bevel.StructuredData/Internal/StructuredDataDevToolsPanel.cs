using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bevel.StructuredData.Internal;

/// <summary>Dev tools panel: structured data findings (site summary, or the current page's issues).</summary>
internal sealed class StructuredDataDevToolsPanel(
    IStructuredDataReport report,
    IOptions<BevelStructuredDataOptions> options,
    IHostEnvironment? env = null,
    LiveReportService? live = null) : IBevelDevToolsPanel
{
    private const int MaxRows = 50;
    private const string DocsUrl = "https://khalidabuhakmeh.github.io/bevel/";

    public string Id => "structureddata.report";
    public string Title => "Structured data";
    public int Order => 300;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Both;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var snapshot = report.GetSnapshot();
        return ValueTask.FromResult(context.PagePath is { } path ? ForPage(snapshot, path) : ForSite(snapshot));
    }

    /// <summary>Live routes are request paths; export routes are output files (<c>posts/a/index.html</c>). Compare in one shape.</summary>
    internal static string NormalizeRoute(string? route)
    {
        var r = (route ?? "").Replace('\\', '/');
        var cut = r.IndexOfAny(['?', '#']);
        if (cut >= 0) r = r[..cut];
        if (!r.StartsWith('/')) r = "/" + r;
        if (r.EndsWith("/index.html", StringComparison.OrdinalIgnoreCase)) r = r[..^"index.html".Length];
        else if (r.EndsWith(".html", StringComparison.OrdinalIgnoreCase)) r = r[..^".html".Length];
        if (r.Length > 1) r = r.TrimEnd('/');
        return r.Length == 0 ? "/" : r;
    }

    private static DevToolsTone Tone(string severity) => severity == "error" ? DevToolsTone.Error : DevToolsTone.Warning;

    /// <summary>Data-free placeholder: the toolbar reads the open page's head tags in the browser.</summary>
    private static readonly DevToolsPageHeadBlock PageHead = new(DevToolsPageHeadVariant.Meta);

    private DevToolsPanelResult ForPage(StructuredDataReportSnapshot snapshot, string pagePath)
    {
        var target = NormalizeRoute(pagePath);
        var issues = snapshot.Pages.Where(p => NormalizeRoute(p.Route) == target).SelectMany(static p => p.Issues).ToList();
        if (issues.Count == 0)
        {
            // "Rendered and clean" is not the same as "never rendered": the live service remembers every checked route.
            if (live is not null && live.TryGetChecked(target, out var nodes))
            {
                return new DevToolsPanelResult
                {
                    Status = DevToolsPanelStatus.Ok, Freshness = DevToolsFreshness.Live, AsOf = snapshot.GeneratedAt, Count = 0,
                    Summary = nodes == 0 ? "No structured data" : "No issues",
                    Blocks = [new DevToolsTextBlock(nodes == 0
                        ? "This page has no structured data."
                        : $"Checked {nodes} structured data node(s) on this page. Nothing to fix."), PageHead]
                };
            }

            return new DevToolsPanelResult
            {
                Status = DevToolsPanelStatus.Unavailable, Freshness = DevToolsFreshness.Unknown, Count = 0,
                Summary = "Not checked yet",
                Blocks = [new DevToolsTextBlock("Open this page to check its structured data."), PageHead]
            };
        }

        var errors = issues.Count(static i => i.Severity == "error");
        var items = issues.Take(MaxRows).Select(i => new DevToolsItem(
            DevToolsText.Safe(i.Property ?? i.NodeType ?? "(document)", 100),
            new DevToolsBadge(DevToolsText.Safe(i.Severity, 20), Tone(i.Severity)),
            DevToolsText.Safe(i.Code, 40),
            DevToolsText.Safe(ShortMessage(i.Message), 200),
            DevToolsText.Safe(Meta(i.NodeType, i.NodeId, target), 200),
            DevToolsUrl.SanitizeLink(i.DocUrl) is { } safe ? new DevToolsLink("Guide", safe) : null)).ToList();
        var blocks = new List<DevToolsBlock> { new DevToolsItemListBlock(items) };
        if (issues.Count > MaxRows) blocks.Add(new DevToolsTextBlock($"Showing {MaxRows} of {issues.Count} issues."));
        blocks.Add(PageHead);
        return new DevToolsPanelResult
        {
            Status = errors > 0 ? DevToolsPanelStatus.Error : DevToolsPanelStatus.Warning,
            Freshness = DevToolsFreshness.Live, AsOf = snapshot.GeneratedAt, Count = issues.Count,
            Summary = errors > 0 ? $"{errors} error(s), {issues.Count - errors} warning(s)" : $"{issues.Count} warning(s)",
            Blocks = blocks
        };
    }

    private static readonly System.Text.RegularExpressions.Regex Urls = new(@"\s*(See\s+)?[A-Za-z][A-Za-z0-9+.\-]*://\S+", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    ///     A short sentence for the item list: the <c>Article node 'id':</c> prefix and any URL (the guide is a link of its own)
    ///     are removed, e.g. <c>Missing recommended property 'dateModified'.</c>
    /// </summary>
    internal static string ShortMessage(string? message)
    {
        var m = message ?? "";
        var node = m.IndexOf(" node ", StringComparison.Ordinal);
        var colon = node >= 0 ? m.IndexOf(": ", node, StringComparison.Ordinal) : -1;
        if (colon > 0 && node < 40) m = m[(colon + 2)..];
        m = Urls.Replace(m, "").Trim();
        if (m.Length == 0) return "";
        m = char.ToUpperInvariant(m[0]) + m[1..];
        return m.EndsWith('.') || m.EndsWith(')') ? m : m + ".";
    }

    /// <summary>The node type plus its <c>@id</c> relative to the page (<c>Article · #article</c>); the host never shows.</summary>
    internal static string Meta(string? type, string? id, string pageRoute)
    {
        var rel = "";
        if (!string.IsNullOrEmpty(id))
        {
            if (Uri.TryCreate(id, UriKind.Absolute, out var u))
            {
                var same = NormalizeRoute(u.AbsolutePath) == pageRoute;
                rel = same ? u.Fragment : u.AbsolutePath.TrimEnd('/') + u.Fragment;
                if (rel.Length == 0) rel = "/";
            }
            else rel = id;
        }

        return string.Join(" · ", new[] { type, rel }.Where(static x => !string.IsNullOrEmpty(x)));
    }

    private DevToolsPanelResult ForSite(StructuredDataReportSnapshot snapshot)
    {
        var all = snapshot.Pages.SelectMany(static p => p.Issues).ToList();
        var errors = all.Count(static i => i.Severity == "error");
        var warnings = all.Count - errors;
        var blocks = new List<DevToolsBlock>();

        var rows = new List<DevToolsKeyValueRow>
        {
            new("Pages with issues", snapshot.Pages.Count.ToString()),
            new("Errors", errors.ToString()),
            new("Warnings", warnings.ToString()),
            new("Rules checked on", DevToolsText.Safe(snapshot.CheckedOn, 40)),
            new("Report file", ReportPath() ?? "(report directory not configured)"),
            new("Docs", "Structured data guide", DocsUrl)
        };
        blocks.Add(new DevToolsKeyValueBlock(rows));

        var byCode = all.GroupBy(static i => (i.Code, i.Severity)).OrderByDescending(static g => g.Count()).Take(10).ToList();
        if (byCode.Count > 0)
            blocks.Add(new DevToolsBadgeListBlock(
                byCode.Select(static g => new DevToolsBadge($"{DevToolsText.Safe(g.Key.Code, 40)} ×{g.Count()}", Tone(g.Key.Severity))).ToList(), "By code"));

        var top = all.Where(static i => i.NodeType is not null && i.Property is not null)
            .GroupBy(static i => DevToolsText.Safe(i.NodeType + "." + i.Property, 100)).OrderByDescending(static g => g.Count()).Take(5).ToList();
        if (top.Count > 0)
            blocks.Add(new DevToolsTableBlock(["Type.property", "Issues"],
                top.Select(static g => (IReadOnlyList<DevToolsCell>)[DevToolsCell.Mono(g.Key), DevToolsCell.Plain(g.Count().ToString())]).ToList(), "Top properties"));

        if (snapshot.Pages.Count > 0)
            blocks.Add(new DevToolsTableBlock(["Page", "Errors", "Warnings"],
                snapshot.Pages.Take(MaxRows).Select(static p => (IReadOnlyList<DevToolsCell>)
                [
                    DevToolsCell.Mono(DevToolsText.Safe(p.Route, 200)),
                    DevToolsCell.Plain(p.Issues.Count(static i => i.Severity == "error").ToString()),
                    DevToolsCell.Plain(p.Issues.Count(static i => i.Severity != "error").ToString())
                ]).ToList(), snapshot.Pages.Count > MaxRows ? $"Pages (first {MaxRows} of {snapshot.Pages.Count})" : "Pages"));
        else
            blocks.Add(new DevToolsTextBlock("No issues recorded yet. Pages are checked as they render."));

        return new DevToolsPanelResult
        {
            Status = errors > 0 ? DevToolsPanelStatus.Error : warnings > 0 ? DevToolsPanelStatus.Warning : DevToolsPanelStatus.Ok,
            Freshness = DevToolsFreshness.Live, AsOf = snapshot.GeneratedAt, Count = snapshot.Pages.Count,
            Summary = all.Count == 0 ? "No issues" : $"{errors} error(s), {warnings} warning(s) on {snapshot.Pages.Count} page(s)",
            Blocks = blocks
        };
    }

    /// <summary>Markdown report location relative to the content root; <c>null</c> when unconfigured or unsafe.</summary>
    private string? ReportPath()
    {
        var root = env?.ContentRootPath ?? Directory.GetCurrentDirectory();
        var dir = ReportFiles.ResolveDirectory(root, options.Value.ReportDirectory);
        return dir is null ? null : DevToolsText.Safe(ReportFiles.DisplayPath(root, dir), 200);
    }
}
