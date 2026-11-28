using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel;

/// <summary>
///     Decides whether an endpoint is protected on the live app (and therefore must not silently become a public
///     static file).
/// </summary>
internal static class BevelAuthorization
{
    /// <summary>
    ///     Protected = not <see cref="IAllowAnonymous" /> and either carries authorization metadata (
    ///     <c>RequireAuthorization()</c>, <c>[Authorize]</c>,
    ///     a policy object, requirement data) or falls under an <see cref="AuthorizationOptions.FallbackPolicy" />.
    ///     Any <see cref="IAuthorizeData" /> counts, even if a customized <c>DefaultPolicy</c> were permissive: Bevel fails
    ///     closed.
    /// </summary>
    public static bool RequiresAuthorization(Endpoint endpoint, bool hasFallbackPolicy)
    {
        var metadata = endpoint.Metadata;
        if (metadata.GetMetadata<IAllowAnonymous>() is not null) return false;

        return hasFallbackPolicy
               || metadata.GetOrderedMetadata<IAuthorizeData>().Count > 0
               || metadata.GetMetadata<AuthorizationPolicy>() is not null
               || metadata.GetOrderedMetadata<IAuthorizationRequirementData>().Count > 0;
    }

    /// <summary>True when a fallback policy applies to endpoints without their own authorization metadata.</summary>
    public static async Task<bool> HasFallbackPolicyAsync(IServiceProvider services)
    {
        var provider = services.GetService<IAuthorizationPolicyProvider>();
        return provider is not null && await provider.GetFallbackPolicyAsync() is not null;
    }
}
