using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>
///     The opt-in canonical trailing-slash redirect (<see cref="BevelOptions.TrailingSlash" />). Called only from inside
///     Bevel page endpoints, so non-Bevel endpoints, static files and dev tools are never affected.
/// </summary>
internal static class BevelCanonicalSlash
{
    /// <summary>A 301 to the canonical slash form of the request path, or <c>null</c> when no redirect applies.</summary>
    public static IResult? TryRedirect(HttpContext http)
    {
        var services = http.RequestServices;
        var options = services.GetService<IOptions<BevelOptions>>()?.Value;
        if (options is null || options.TrailingSlash == BevelTrailingSlash.Default ||
            !options.RedirectToCanonicalSlash) return null;

        var request = http.Request;
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method)) return null;
        if (services.GetService<BevelExportState>()?.Active == true) return null; // export requests are never redirected
        if (http.GetEndpoint()?.Metadata.GetMetadata<BevelAliasMarker>() is not null) return null;

        var raw = request.Path.ToUriComponent(); // still encoded
        if (raw.Length == 0 || raw == "/") return null;

        var trimmed = raw.TrimEnd('/');
        if (trimmed.Length == 0) return null; // only slashes
        var last = trimmed[(trimmed.LastIndexOf('/') + 1)..];
        if (BevelOutputPathResolver.HasFileExtension(Uri.UnescapeDataString(last))) return null;

        var hasSlash = raw.EndsWith('/');
        string canonical;
        if (options.TrailingSlash == BevelTrailingSlash.Always)
        {
            if (hasSlash) return null;
            canonical = raw + "/";
        }
        else
        {
            if (!hasSlash) return null;
            canonical = trimmed;
        }

        // Same precedence as ISiteLinks: configured PathBase, else the request's PathBase.
        var pathBase = BevelPathBase.Effective(options.PathBase, false, http);
        var location = pathBase + canonical + request.QueryString.Value;
        return BevelSafeUrl.IsLocal(location) ? Results.Redirect(location, true) : null;
    }
}
