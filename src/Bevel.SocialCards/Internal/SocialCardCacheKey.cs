using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace Bevel.SocialCards.Internal;

/// <summary>Builds the pre-key (everything known before rendering) and the full key (pre-key + served assets).</summary>
internal static class SocialCardCacheKey
{
    /// <summary>Package informational version + Meziantou.Framework.WebPlatform assembly version.</summary>
    public static string CurrentVersion()
    {
        var pkg = typeof(SocialCardHtmlEngine).Assembly;
        var info = pkg.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? pkg.GetName().Version?.ToString() ?? "0";
        var engine = typeof(Meziantou.Framework.WebPlatform.Dom.BrowsingContext).Assembly.GetName().Version?.ToString() ?? "0";
        return $"{info}|engine:{engine}";
    }

    public static string PreKey(string html, string version, SocialCardViewport viewport, string rendererType, string? templateTypeName, string? styleName, IEnumerable<string>? extraParts = null)
    {
        var sb = new StringBuilder();
        Append(sb, "html", html);
        Append(sb, "version", version);
        Append(sb, "viewport", $"{viewport.Width}x{viewport.Height}@{viewport.DevicePixelRatio.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        Append(sb, "renderer", rendererType);
        Append(sb, "template", templateTypeName ?? "");
        Append(sb, "style", styleName ?? "");
        if (extraParts is not null) foreach (var p in extraParts) Append(sb, "part", p);
        return Hash(sb.ToString());
    }

    public static string FullKey(string preKey, IEnumerable<SocialCardServedAsset> assets, IEnumerable<string> misses)
    {
        var sb = new StringBuilder();
        Append(sb, "pre", preKey);
        foreach (var a in assets.OrderBy(a => a.Url, StringComparer.Ordinal)) Append(sb, "asset", a.Url + "\n" + a.Sha256);
        foreach (var m in misses.Order(StringComparer.Ordinal)) Append(sb, "miss", m);
        return Hash(sb.ToString());
    }

    private static void Append(StringBuilder sb, string label, string value) => sb.Append(label).Append(':').Append(value.Length).Append(':').Append(value).Append('\n');

    private static string Hash(string s) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
