using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Bevel;

/// <summary>
///     The embedded dev tools assets, served from an exact allowlist (the request never picks a resource name). They are
///     embedded resources, not static web assets, so they can never reach an export or a published site.
/// </summary>
internal static class DevToolsAssets
{
    private static readonly Dictionary<string, (string Resource, string ContentType)> Map = new(StringComparer.Ordinal)
    {
        ["toolbar.js"] = ("Bevel.DevTools.toolbar.js", "text/javascript; charset=utf-8"),
        ["devtools.css"] = ("Bevel.DevTools.devtools.css", "text/css; charset=utf-8")
    };

    private static readonly ConcurrentDictionary<string, byte[]> Cache = new(StringComparer.Ordinal);
    private static readonly Assembly Asm = typeof(DevToolsAssets).Assembly;

    /// <summary>The allowlisted asset names.</summary>
    internal static IEnumerable<string> Names => Map.Keys;

    /// <summary>The manifest resource name for an allowlisted asset, else null.</summary>
    internal static string? ResourceName(string name)
    {
        return Map.TryGetValue(name, out var e) ? e.Resource : null;
    }

    /// <summary>Serves <c>name</c> (e.g. <c>toolbar.js</c>); false when it is not allowlisted or missing.</summary>
    public static async Task<bool> TryServeAsync(HttpContext context, string name, bool head)
    {
        if (!Map.TryGetValue(name, out var entry)) return false;
        var bytes = Cache.GetOrAdd(name, static (n, state) =>
        {
            using var s = Asm.GetManifestResourceStream(state);
            if (s is null) return [];
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }, entry.Resource);
        if (bytes.Length == 0) return false;

        var etag = $"\"{Asm.ManifestModule.ModuleVersionId:N}-{name}\"";
        var response = context.Response;
        response.Headers.ETag = etag;
        var inm = context.Request.Headers.IfNoneMatch;
        if (inm.Count > 0 && inm.Any(v => v is not null && v.Split(',').Any(t => t.Trim() == etag)))
        {
            response.StatusCode = StatusCodes.Status304NotModified;
            return true;
        }

        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = entry.ContentType;
        response.ContentLength = bytes.Length;
        if (!head) await response.Body.WriteAsync(bytes, context.RequestAborted);
        return true;
    }
}
