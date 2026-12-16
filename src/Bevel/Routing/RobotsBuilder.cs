using System.Text;

namespace Bevel;

/// <summary>
///     Fluent builder for <c>robots.txt</c>, used by <c>MapRobots(robots =&gt; ...)</c>. Entries are written in the order
///     they are added. Paths are site-relative and get <see cref="BevelOptions.PathBase" />.
/// </summary>
public sealed class RobotsBuilder
{
    internal static string NoLineBreaks(string value, string name)
    {
        if (value.AsSpan().IndexOfAny('\r', '\n') >= 0)
            throw new ArgumentException("Value must not contain CR or LF characters (robots.txt directive injection).", name);
        return value;
    }

    private readonly List<object> _entries = [];
    private readonly List<string> _sitemaps = [];
    private string? _defaultSitemap = "/sitemap.xml";

    /// <summary>Adds a comment (<c># text</c>). Multi-line text becomes one comment line per line.</summary>
    public RobotsBuilder Comment(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _entries.Add(new CommentEntry(text));
        return this;
    }

    /// <summary>Allows everything for the given agents (none means <c>*</c>): an empty <c>Disallow:</c>.</summary>
    public RobotsBuilder AllowAll(params string[] agents)
    {
        _entries.Add(new GroupEntry(Agents(agents), [new Rule("Disallow", "", false)], null));
        return this;
    }

    /// <summary>Disallows <c>/</c> (with the path base) for the given agents (none means <c>*</c>).</summary>
    public RobotsBuilder DisallowAll(params string[] agents)
    {
        _entries.Add(new GroupEntry(Agents(agents), [new Rule("Disallow", "/", true)], null));
        return this;
    }

    /// <summary>Adds a group for <paramref name="userAgent" /> with the rules set in <paramref name="configure" />.</summary>
    public RobotsBuilder Agent(string userAgent, Action<RobotsAgentRule> configure)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userAgent);
        ArgumentNullException.ThrowIfNull(configure);
        var rule = new RobotsAgentRule();
        configure(rule);
        NoLineBreaks(userAgent, nameof(userAgent));
        _entries.Add(new GroupEntry([userAgent.Trim()], rule.Rules, rule.Delay));
        return this;
    }

    /// <summary>Adds an extra <c>Sitemap:</c> line: a site-relative route (needs <c>SiteUrl</c>) or an absolute http(s) URL.</summary>
    public RobotsBuilder Sitemap(string routeOrUrl)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(routeOrUrl);
        NoLineBreaks(routeOrUrl, nameof(routeOrUrl));
        _sitemaps.Add(routeOrUrl.Trim());
        return this;
    }

    /// <summary>Omits the default <c>/sitemap.xml</c> line.</summary>
    public RobotsBuilder NoDefaultSitemap()
    {
        _defaultSitemap = null;
        return this;
    }

    /// <summary>Replaces the default <c>/sitemap.xml</c> sitemap route.</summary>
    public RobotsBuilder DefaultSitemap(string route)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(route);
        NoLineBreaks(route, nameof(route));
        _defaultSitemap = route.Trim();
        return this;
    }

    private static string[] Agents(string[] agents)
    {
        ArgumentNullException.ThrowIfNull(agents);
        if (agents.Length == 0) return ["*"];
        foreach (var a in agents) ArgumentException.ThrowIfNullOrWhiteSpace(a);
        foreach (var a in agents) NoLineBreaks(a, nameof(agents));
        return agents.Select(static a => a.Trim()).ToArray();
    }

    internal string Build(ISiteLinks links, BevelOptions options)
    {
        var sb = new StringBuilder();
        var groups = 0;
        var needBlank = false;
        foreach (var entry in _entries)
        {
            if (entry is CommentEntry c)
            {
                if (needBlank && !EndsBlank(sb)) sb.Append('\n');
                needBlank = false;
                foreach (var line in c.Text.Replace("\r", "").Split('\n')) sb.Append("# ").Append(line).Append('\n');
                continue;
            }

            var g = (GroupEntry)entry;
            if (needBlank && !EndsBlank(sb)) sb.Append('\n');
            groups++;
            foreach (var a in g.Agents) sb.Append("User-agent: ").Append(a).Append('\n');
            foreach (var r in g.Rules)
            {
                var path = r.Path.Length == 0 ? "" : links.Asset(r.Path);
                sb.Append(r.Directive).Append(':');
                if (path.Length > 0) sb.Append(' ').Append(path);
                sb.Append('\n');
            }

            if (g.Delay is { } d) sb.Append("Crawl-delay: ").Append(d).Append('\n');
            needBlank = true;
        }

        if (groups == 0)
        {
            if (sb.Length > 0) sb.Append('\n');
            sb.Append("User-agent: *\nDisallow:\n");
        }

        var sitemaps = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in (_defaultSitemap is null ? Enumerable.Empty<string>() : [_defaultSitemap]).Concat(_sitemaps))
        {
            string url;
            if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                url = s;
            else if (options.SiteUrl is null) continue;
            else url = links.AbsoluteUrl(links.Asset(BevelRouteTemplate.NormalizeRoute(s)));
            if (seen.Add(url)) sitemaps.Add(url);
        }

        if (sitemaps.Count > 0)
        {
            sb.Append('\n');
            foreach (var s in sitemaps) sb.Append("Sitemap: ").Append(s).Append('\n');
        }

        return sb.ToString();
    }

    private static bool EndsBlank(StringBuilder sb) => sb.Length >= 2 && sb[^1] == '\n' && sb[^2] == '\n';

    internal sealed record Rule(string Directive, string Path, bool _);

    private sealed record CommentEntry(string Text);

    private sealed record GroupEntry(string[] Agents, IReadOnlyList<Rule> Rules, int? Delay);
}

/// <summary>Rules for one user agent in <see cref="RobotsBuilder.Agent" />.</summary>
public sealed class RobotsAgentRule
{
    internal List<RobotsBuilder.Rule> Rules { get; } = [];
    internal int? Delay { get; private set; }

    /// <summary>Adds an <c>Allow:</c> line for a site-relative path.</summary>
    public RobotsAgentRule Allow(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        RobotsBuilder.NoLineBreaks(path, nameof(path));
        Rules.Add(new RobotsBuilder.Rule("Allow", path, true));
        return this;
    }

    /// <summary>Adds a <c>Disallow:</c> line for a site-relative path (empty allows everything).</summary>
    public RobotsAgentRule Disallow(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        RobotsBuilder.NoLineBreaks(path, nameof(path));
        Rules.Add(new RobotsBuilder.Rule("Disallow", path, true));
        return this;
    }

    /// <summary>Sets <c>Crawl-delay:</c> in seconds.</summary>
    public RobotsAgentRule CrawlDelay(int seconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        Delay = seconds;
        return this;
    }
}
