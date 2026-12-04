using Microsoft.AspNetCore.Http;

namespace Bevel;

/// <summary>Where the dev tools live relative to a request (Bevel's PathBase and the host's PathBase).</summary>
internal static class DevToolsPaths
{
    /// <summary>
    ///     When the request is for the dev tools: the URL base that reaches them (no trailing slash) and the rest of the
    ///     path after it (empty or starting with <c>/</c>). Otherwise null.
    /// </summary>
    public static (string BasePath, string Tail)? Resolve(HttpRequest request, string bevelBase, string devPath)
    {
        var requestBase = request.PathBase.Value ?? "";
        var path = request.Path.Value ?? "";
        var full = requestBase + path;
        foreach (var prefix in new[] { bevelBase + devPath, devPath })
            if (After(full, prefix) is { } rest)
                return (prefix, rest);
        if (requestBase.Length > 0 && After(path, devPath) is { } r) return (requestBase + devPath, r);
        return null;
    }

    private static string? After(string path, string prefix)
    {
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        if (path.Length == prefix.Length) return "";
        return path[prefix.Length] == '/' ? path[prefix.Length..] : null;
    }

    /// <summary>The URL base of the dev tools as seen from an ordinary page request.</summary>
    public static string BaseFor(HttpRequest request, string bevelBase, string devPath)
    {
        var full = (request.PathBase.Value ?? "") + (request.Path.Value ?? "");
        if (bevelBase.Length > 0 && full.StartsWith(bevelBase, StringComparison.OrdinalIgnoreCase) &&
            (full.Length == bevelBase.Length || full[bevelBase.Length] == '/'))
            return bevelBase + devPath;
        return (request.PathBase.Value ?? "") + devPath;
    }
}
