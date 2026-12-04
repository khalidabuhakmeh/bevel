using System.Text.RegularExpressions;

namespace Bevel.Prebuild.BuildInfo;

/// <summary>Turns git remote URLs into credential-free <c>https://host/owner/repo</c> URLs. Pure.</summary>
internal static partial class RepositoryUrlNormalizer
{
    [GeneratedRegex(@"^(?:[^@/\s:]+@)?(?<host>[A-Za-z0-9.\-]{2,}):(?<path>[^\s\\]+)$")]
    private static partial Regex ScpLike();

    [GeneratedRegex(@"^[A-Za-z0-9.\-]+$")]
    private static partial Regex HostPattern();

    /// <summary>
    ///     Normalises a remote URL; null for null/blank, <c>file://</c>, local paths or unparseable input. Userinfo,
    ///     query, fragment, a trailing slash and a <c>.git</c> suffix are removed; ssh ports are dropped.
    /// </summary>
    public static string? Normalize(string? remote)
    {
        if (string.IsNullOrWhiteSpace(remote)) return null;
        var s = remote.Trim();

        string host;
        string path;
        int? port = null;
        var https = false;

        if (s.Contains("://", StringComparison.Ordinal))
        {
            if (!Uri.TryCreate(s, UriKind.Absolute, out var uri)) return null;
            switch (uri.Scheme)
            {
                case "https":
                case "http":
                    https = true;
                    if (!uri.IsDefaultPort) port = uri.Port;
                    break;
                case "ssh":
                case "git":
                case "git+ssh":
                case "ssh+git":
                    break;
                default:
                    return null;
            }

            host = uri.Host;
            path = Uri.UnescapeDataString(uri.AbsolutePath);
        }
        else
        {
            var m = ScpLike().Match(s);
            if (!m.Success) return null;
            host = m.Groups["host"].Value;
            path = m.Groups["path"].Value;
        }

        if (!HostPattern().IsMatch(host)) return null;
        path = path.Trim('/');
        if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) path = path[..^4];
        path = path.TrimEnd('/');
        if (path.Length == 0 || path.Contains('\\') || path.Any(char.IsControl) || path.Contains(' ')) return null;

        var portPart = https && port is { } p ? ":" + p.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
        return $"https://{host.ToLowerInvariant()}{portPart}/{path}";
    }

    /// <summary>
    ///     Returns an absolute http(s) URL without userinfo or fragment, or null for anything else. Used for CI run links.
    /// </summary>
    public static string? SanitizeHttpUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme is not ("http" or "https")) return null;
        if (!HostPattern().IsMatch(uri.Host)) return null;
        var port = uri.IsDefaultPort ? "" : ":" + uri.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return $"{uri.Scheme}://{uri.Host}{port}{uri.PathAndQuery}";
    }

    /// <summary>
    ///     Builds a commit link for GitHub, GitLab and Azure DevOps repositories; null for other hosts.
    /// </summary>
    public static string? CommitUrl(string? normalizedRepositoryUrl, string? hash)
    {
        if (normalizedRepositoryUrl is null || string.IsNullOrEmpty(hash)) return null;
        if (!Uri.TryCreate(normalizedRepositoryUrl, UriKind.Absolute, out var uri)) return null;
        var host = uri.Host;
        if (host == "github.com") return $"{normalizedRepositoryUrl}/commit/{hash}";
        if (host == "gitlab.com" || host.StartsWith("gitlab.", StringComparison.Ordinal))
            return $"{normalizedRepositoryUrl}/-/commit/{hash}";
        if (host == "dev.azure.com") return $"{normalizedRepositoryUrl}/commit/{hash}";
        return null;
    }
}
