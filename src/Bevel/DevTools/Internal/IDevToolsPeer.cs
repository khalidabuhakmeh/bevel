using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace Bevel;

/// <summary>
///     Where the dev tools gate learns who is connected. The default reads the transport-level peer address from
///     <see cref="IHttpConnectionFeature" /> (never <c>X-Forwarded-*</c>). Replaceable by tests.
/// </summary>
internal interface IDevToolsPeer
{
    IPAddress? GetRemoteAddress(HttpContext context);
}

internal sealed class DefaultDevToolsPeer : IDevToolsPeer
{
    public IPAddress? GetRemoteAddress(HttpContext context)
    {
        return context.Features.Get<IHttpConnectionFeature>()?.RemoteIpAddress;
    }
}
