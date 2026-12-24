using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Bevel;

/// <summary>
///     ASP.NET Core middleware extensions for serving content-hash fingerprinted Bevel assets with long-lived immutable
///     cache headers.
/// </summary>
public static class BevelAssetCachingExtensions
{
    /// <summary>
    ///     Sets <c>Cache-Control: public, max-age=31536000, immutable</c> on successful <c>GET</c>/<c>HEAD</c> responses
    ///     for fingerprinted assets listed in <c>.bevel-output.json</c> when running outside Development and no
    ///     <c>Cache-Control</c> header is already set. Call before <c>app.UseStaticFiles()</c>.
    /// </summary>
    public static IApplicationBuilder UseBevelAssetCaching(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.UseMiddleware<BevelAssetCachingMiddleware>();
    }
}

internal sealed class BevelAssetCachingMiddleware(RequestDelegate next, BevelProductionFingerprintStore store)
{
    private const string ImmutableCacheControl = "public, max-age=31536000, immutable";

    public Task InvokeAsync(HttpContext context)
    {
        if ((HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)) &&
            store.IsFingerprintedAsset(context.Request.Path.Value))
        {
            context.Response.OnStarting(static state =>
            {
                var http = (HttpContext)state;
                var status = http.Response.StatusCode;
                if ((status is >= StatusCodes.Status200OK and < StatusCodes.Status300MultipleChoices
                     || status == StatusCodes.Status304NotModified)
                    && !http.Response.Headers.ContainsKey(HeaderNames.CacheControl))
                {
                    http.Response.Headers.CacheControl = ImmutableCacheControl;
                }

                return Task.CompletedTask;
            }, context);
        }

        return next(context);
    }
}
