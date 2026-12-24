using System.Text.RegularExpressions;

namespace Bevel;

/// <summary>
///     Options for the Development-only Bevel dev tools: the in-page toolbar, the <c>/_bevel</c> page and the
///     <c>/_bevel/api/v1</c> JSON API. Set them through <see cref="BevelOptions.DevTools" />. Dev tools are never active
///     outside the Development environment and never during a static export, whatever these options say.
/// </summary>
public sealed partial class BevelDevToolsOptions
{
    /// <summary>The longest <see cref="Path" /> accepted.</summary>
    internal const int MaxPathLength = 128;

    private string _path = "/_bevel";
    private TimeSpan _panelTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    ///     Turns dev tools on or off. Default <c>true</c>: on in the Development environment (and only there). Set it to
    ///     <c>false</c> to disable the toolbar, the page and the API completely.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Injects the dev tools toolbar into HTML pages served in Development. Default <c>true</c>.</summary>
    public bool Toolbar { get; set; } = true;

    /// <summary>
    ///     Adds <c>Cache-Control: no-store</c> to successful <c>GET</c>/<c>HEAD</c> responses in Development when no
    ///     <c>Cache-Control</c> header is already set, preventing browsers from serving stale HTML, CSS, images or
    ///     fonts from heuristic disk cache during local editing. Default <c>true</c>. Never active outside
    ///     Development or during a static export.
    /// </summary>
    public bool DisableBrowserCache { get; set; } = true;

    /// <summary>
    ///     Enables in-process Development live reload over <c>/_bevel/live</c> (SSE): hot-swaps CSS in place,
    ///     cache-busts images, reloads <c>Data/</c> and <c>bevel.json</c> snapshots in memory without restarting
    ///     Kestrel, and shows non-fatal diagnostic banners on data errors. Default <c>true</c>. Never active outside
    ///     Development or during a static export.
    /// </summary>
    public bool LiveReload { get; set; } = true;

    /// <summary>
    ///     URL path of the dev tools, relative to <see cref="BevelOptions.PathBase" />. Default <c>/_bevel</c>. Must start
    ///     with <c>/</c> and consist of one or more segments of letters, digits, <c>-</c>, <c>_</c>, <c>.</c> and
    ///     <c>~</c>, with no <c>..</c>, query, fragment or trailing slash (a trailing slash is removed).
    /// </summary>
    public string Path
    {
        get => _path;
        set => _path = value is null ? throw new ArgumentNullException(nameof(value)) : Normalize(value);
    }

    /// <summary>
    ///     Allows requests from non-loopback peers (for example a container or a LAN device). Default <c>false</c>: only
    ///     loopback connections are served and every other request gets a 404. Turning this on logs warning BEVEL128;
    ///     the <c>Host</c> allowlist (<see cref="AllowedHosts" />) still applies. Never enable it on an untrusted network.
    /// </summary>
    public bool AllowRemote { get; set; }

    /// <summary>
    ///     Extra <c>Host</c> names accepted when <see cref="AllowRemote" /> is on, for example <c>my-box.local</c> or
    ///     <c>*.dev.example</c>. Ports are ignored. <c>localhost</c>, <c>127.0.0.1</c>, <c>[::1]</c> and
    ///     <c>*.localhost</c> are always accepted. Ignored while <see cref="AllowRemote" /> is <c>false</c>.
    /// </summary>
    public IList<string> AllowedHosts { get; } = new List<string>();

    /// <summary>
    ///     How long one panel may take before it is reported as failed. Default 2 seconds; must be greater than zero.
    /// </summary>
    public TimeSpan PanelTimeout
    {
        get => _panelTimeout;
        set => _panelTimeout = value;
    }

    /// <summary>Throws <see cref="InvalidOperationException" /> with a clear message when the options are not valid.</summary>
    internal void Validate()
    {
        if (PanelTimeout <= TimeSpan.Zero)
            throw new InvalidOperationException(
                $"BevelOptions.DevTools.PanelTimeout must be greater than zero (was {PanelTimeout}). Use a value such as TimeSpan.FromSeconds(2).");
        foreach (var host in AllowedHosts)
            if (string.IsNullOrWhiteSpace(host) || host.Any(static c => char.IsControl(c) || char.IsWhiteSpace(c) || c == '/'))
                throw new InvalidOperationException(
                    "BevelOptions.DevTools.AllowedHosts entries must be host names such as 'my-box.local' or '*.dev.example' (no scheme, path or spaces).");
    }

    /// <summary>Validates and normalizes a dev tools path (no trailing slash); throws <see cref="ArgumentException" />.</summary>
    internal static string Normalize(string value)
    {
        var v = value.Trim();
        if (v.Length > 1 && v.EndsWith('/')) v = v.TrimEnd('/');
        if (v.Length == 0 || v[0] != '/' || v.Length == 1 || v.Length > MaxPathLength || v.Contains("//", StringComparison.Ordinal) ||
            v.Contains("..", StringComparison.Ordinal) || !SafePath().IsMatch(v))
            throw new ArgumentException(
                $"BevelOptions.DevTools.Path '{value}' must start with '/' and contain one or more segments of letters, digits, '-', '_', '.' or '~' (for example '/_bevel' or '/tools/bevel'), with no '..', query or fragment.",
                nameof(value));
        return v;
    }

    [GeneratedRegex(@"^(/[A-Za-z0-9_~-][A-Za-z0-9._~-]*)+$", RegexOptions.CultureInvariant)]
    private static partial Regex SafePath();
}
