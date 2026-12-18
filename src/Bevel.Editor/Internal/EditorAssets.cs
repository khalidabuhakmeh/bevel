using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.AspNetCore.Http;

namespace Bevel.Editor.Internal;

/// <summary>
///     Serves the embedded editor assets from an exact allowlist (never static web assets, so they can never reach an
///     export or published site).
/// </summary>
internal static class EditorAssets
{
    private static readonly Dictionary<string, (string Resource, string ContentType)> Map = new(StringComparer.Ordinal)
    {
        ["editor.js"] = ("Bevel.Editor.editor.js", "text/javascript; charset=utf-8"),
        ["editor.css"] = ("Bevel.Editor.editor.css", "text/css; charset=utf-8")
    };

    private static readonly ConcurrentDictionary<string, byte[]> Cache = new(StringComparer.Ordinal);
    private static readonly Assembly Asm = typeof(EditorAssets).Assembly;

    public static async Task<bool> TryServeAsync(HttpContext context, string name, bool head)
    {
        if (!Map.TryGetValue(name, out var entry)) return false;

        var bytes = Cache.GetOrAdd(name, static (_, resourceName) =>
        {
            using var s = Asm.GetManifestResourceStream(resourceName);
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
