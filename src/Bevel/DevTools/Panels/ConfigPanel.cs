using System.Reflection;
using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>
///     <c>bevel.config</c>: an <em>allowlist</em> of options (R6): environment, SiteUrl (sanitized), PathBase,
///     OutputStyle, TrailingSlash, RedirectToCanonicalSlash, ExportOnStart, RewriteHtmlLinks, dev tools options (<c>AllowedHosts</c> reduced to a count) and the
///     Bevel version. Nothing else is read.
/// </summary>
internal sealed class ConfigPanel(IOptions<BevelOptions> options) : IBevelDevToolsPanel
{
    public string Id => "bevel.config";
    public string Title => "Config";
    public int Order => 30;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var dt = o.DevTools;
        var version = typeof(BevelOptions).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion ?? typeof(BevelOptions).Assembly.GetName().Version?.ToString();
        var siteUrl = DevToolsUrl.Sanitize(o.SiteUrl);
        var rows = new List<DevToolsKeyValueRow>
        {
            new("Environment", DevToolsText.Safe(context.EnvironmentName)),
            new("SiteUrl", siteUrl ?? "(not set)", siteUrl),
            new("PathBase", string.IsNullOrEmpty(o.PathBase) ? "(none)" : DevToolsText.Safe(o.PathBase)),
            new("OutputStyle", o.OutputStyle.ToString()),
            new("TrailingSlash", o.TrailingSlash.ToString()),
            new("RedirectToCanonicalSlash", o.RedirectToCanonicalSlash.ToString()),
            new("ExportOnStart", o.ExportOnStart?.ToString() ?? "(default)"),
            new("RewriteHtmlLinks", o.RewriteHtmlLinks.ToString()),
            new("DevTools.Enabled", dt.Enabled.ToString()),
            new("DevTools.Toolbar", dt.Toolbar.ToString()),
            new("DevTools.Path", DevToolsText.Safe(dt.Path)),
            new("DevTools.AllowedHosts", $"{dt.AllowedHosts.Count} configured"),
            new("DevTools.PanelTimeout", $"{dt.PanelTimeout.TotalMilliseconds:0} ms"),
            new("Bevel version", DevToolsText.Safe(version ?? "unknown", 100))
        };
        var blocks = new List<DevToolsBlock>
        {
            new DevToolsKeyValueBlock(rows)
        };
        if (dt.AllowRemote)
            blocks.Insert(0, new DevToolsBadgeListBlock(
                [new DevToolsBadge("AllowRemote is on: dev tools are reachable from non-loopback peers", DevToolsTone.Warning)]));
        return ValueTask.FromResult(new DevToolsPanelResult
        {
            Status = dt.AllowRemote ? DevToolsPanelStatus.Warning : DevToolsPanelStatus.Ok,
            Summary = dt.AllowRemote ? "AllowRemote on" : null, Blocks = blocks
        });
    }
}
