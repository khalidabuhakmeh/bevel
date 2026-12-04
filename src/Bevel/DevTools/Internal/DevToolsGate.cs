using System.Net;
using Microsoft.AspNetCore.Http;

namespace Bevel;

/// <summary>The network and Host checks of the dev tools (N1, R3). Pure functions, so they are easy to test.</summary>
internal static class DevToolsGate
{
    /// <summary>Loopback (including IPv4-mapped IPv6) only; null is never allowed.</summary>
    public static bool IsPeerAllowed(IPAddress? peer, bool allowRemote)
    {
        if (allowRemote) return true;
        if (peer is null) return false;
        if (peer.IsIPv4MappedToIPv6) peer = peer.MapToIPv4();
        return IPAddress.IsLoopback(peer);
    }

    /// <summary>
    ///     Host allowlist (ports ignored, case-insensitive): <c>localhost</c>, <c>127.0.0.1</c>, <c>[::1]</c>,
    ///     <c>*.localhost</c>, plus <paramref name="extraHosts" /> (only passed when AllowRemote is on).
    /// </summary>
    public static bool IsHostAllowed(HostString host, IEnumerable<string>? extraHosts)
    {
        if (!host.HasValue) return false;
        var h = host.Host.TrimEnd('.');
        if (h.Length == 0) return false;
        if (h.Equals("localhost", StringComparison.OrdinalIgnoreCase) || h == "127.0.0.1" ||
            h.Equals("[::1]", StringComparison.OrdinalIgnoreCase) ||
            h.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
            return true;
        if (extraHosts is null) return false;
        foreach (var entry in extraHosts)
        {
            var e = StripPort(entry.Trim()).TrimEnd('.');
            if (e.Length == 0) continue;
            if (e.StartsWith("*.", StringComparison.Ordinal))
            {
                if (h.EndsWith(e[1..], StringComparison.OrdinalIgnoreCase) && h.Length > e.Length - 1) return true;
            }
            else if (h.Equals(e, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string StripPort(string host)
    {
        if (host.StartsWith('['))
        {
            var close = host.IndexOf(']');
            return close >= 0 ? host[..(close + 1)] : host;
        }

        var colon = host.LastIndexOf(':');
        return colon > 0 && host.IndexOf(':') == colon ? host[..colon] : host;
    }

    /// <summary>Applies the R5 headers to a dev tools response.</summary>
    public static void ApplySecurityHeaders(HttpResponse response, bool page)
    {
        var h = response.Headers;
        h.CacheControl = "no-store";
        h.XContentTypeOptions = "nosniff";
        h["Referrer-Policy"] = "no-referrer";
        h.XFrameOptions = "DENY";
        if (page)
            h.ContentSecurityPolicy =
                "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self' data:; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
    }
}
