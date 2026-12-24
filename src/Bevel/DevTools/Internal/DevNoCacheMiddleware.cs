using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Bevel;

/// <summary>
///     Adds <c>Cache-Control: no-store</c> to 2xx and 304 <c>GET</c>/<c>HEAD</c> responses in Development when the
///     response did not already set a <c>Cache-Control</c> header. Prevents RFC 9110 heuristic caching of static
///     assets (CSS, images, fonts) and HTML during local editing without overwriting explicit caching headers.
/// </summary>
internal sealed class DevNoCacheMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
        {
            context.Response.OnStarting(static state =>
            {
                var http = (HttpContext)state;
                var status = http.Response.StatusCode;
                if ((status is >= StatusCodes.Status200OK and < StatusCodes.Status300MultipleChoices
                     || status == StatusCodes.Status304NotModified)
                    && !http.Response.Headers.ContainsKey(HeaderNames.CacheControl))
                {
                    http.Response.Headers.CacheControl = "no-store";
                }

                return Task.CompletedTask;
            }, context);
        }

        return next(context);
    }
}
