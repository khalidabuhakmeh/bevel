using System.Text.RegularExpressions;

namespace Bevel;

/// <summary>Where a dev tools panel is shown.</summary>
public enum DevToolsPanelScope
{
    /// <summary>The whole site: the <c>/_bevel</c> page and the <c>site</c> API.</summary>
    Site = 0,

    /// <summary>One page: the toolbar and the <c>page</c> API.</summary>
    Page = 1,

    /// <summary>Both the site view and the page view.</summary>
    Both = 2
}

/// <summary>
///     One panel of the Bevel dev tools (Development only). A panel feeds the toolbar, the <c>/_bevel</c> page and the
///     JSON API identically: it returns data (<see cref="DevToolsPanelResult" />), never markup. Register it with
///     <see cref="DevToolsServiceCollectionExtensions.AddBevelDevToolsPanel{TPanel}" />.
///     <para>
///         Rules: do not return secrets, environment variables, connection strings, absolute file paths or content
///         payloads; keep <see cref="GetAsync" /> fast (it is cancelled after <see cref="BevelDevToolsOptions.PanelTimeout" />);
///         every string and link is sanitized by Bevel before it leaves the process, but sanitizing at the source is
///         still your job. A panel that throws or times out is shown as failed and never affects other panels.
///     </para>
/// </summary>
public interface IBevelDevToolsPanel
{
    /// <summary>
    ///     Stable, namespaced id such as <c>bevel.routes</c> or <c>structureddata.issues</c>. Must match
    ///     <c>^[a-z0-9]+(\.[a-z0-9-]+)+$</c> (see <see cref="DevToolsPanelId.IsValid" />); a panel with an invalid or
    ///     duplicate id is ignored.
    /// </summary>
    string Id { get; }

    /// <summary>Short human title.</summary>
    string Title { get; }

    /// <summary>Sort order, ascending; ties are broken by <see cref="Id" />.</summary>
    int Order { get; }

    /// <summary>Whether the panel applies to the site, a page, or both.</summary>
    DevToolsPanelScope Scope { get; }

    /// <summary>
    ///     Produces the panel's data. <see cref="DevToolsContext.PagePath" /> is <c>null</c> for site requests. The panel
    ///     is resolved in a fresh DI scope per request, so it may depend on scoped services.
    /// </summary>
    ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken);
}

/// <summary>Validation of dev tools panel ids.</summary>
public static partial class DevToolsPanelId
{
    [GeneratedRegex(@"^[a-z0-9]+(\.[a-z0-9-]+)+$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    /// <summary>True when <paramref name="id" /> matches <c>^[a-z0-9]+(\.[a-z0-9-]+)+$</c> and is at most 64 characters.</summary>
    public static bool IsValid(string? id)
    {
        return id is { Length: > 0 and <= 64 } && Pattern().IsMatch(id);
    }
}
