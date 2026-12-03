using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Bevel.SocialCards.Internal;

/// <summary>
///     PNG response with a strong <c>ETag</c> (SHA-256 of the bytes) and <c>Cache-Control: no-cache</c> (browsers revalidate
///     every time, so a changed background or font shows on reload). A matching <c>If-None-Match</c> returns 304. Static
///     export runs the same result against a request without that header, so it writes the exact PNG bytes.
/// </summary>
internal sealed class SocialCardPngResult(byte[] png) : IResult
{
    public static string ETagFor(byte[] png) => "\"" + Convert.ToHexStringLower(SHA256.HashData(png))[..32] + "\"";

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        var etag = ETagFor(png);
        var response = httpContext.Response;
        response.Headers.ETag = etag;
        response.Headers.CacheControl = "no-cache";

        if (httpContext.Request.Headers.TryGetValue(HeaderNames.IfNoneMatch, out var inm) && Matches(inm.ToString(), etag))
        {
            response.StatusCode = StatusCodes.Status304NotModified;
            return;
        }

        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "image/png";
        response.ContentLength = png.Length;
        await response.Body.WriteAsync(png, httpContext.RequestAborted).ConfigureAwait(false);
    }

    private static bool Matches(string header, string etag)
    {
        foreach (var part in header.Split(','))
        {
            var t = part.Trim();
            if (t == "*") return true;
            if (t.StartsWith("W/", StringComparison.Ordinal)) t = t[2..];
            if (string.Equals(t, etag, StringComparison.Ordinal)) return true;
        }

        return false;
    }
}
