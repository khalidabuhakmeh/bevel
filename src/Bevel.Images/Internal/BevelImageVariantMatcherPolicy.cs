using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Matching;
using Microsoft.Extensions.Options;

namespace Bevel.Images.Internal;

/// <summary>
///     Stops unguarded Bevel parameter routes (such as <c>/{Section}/{Folder}/{Slug}</c>) from claiming requests for
///     live-rendered image variants in <see cref="DevVariantRegistry" /> when <see cref="ImagesDevMiddleware" /> runs
///     after <c>next(app)</c> outside Development. Literal routes and guarded endpoints (authorization, fallback policy,
///     endpoint filters, CORS, rate limiting, etc.) always win.
/// </summary>
internal sealed class BevelImageVariantMatcherPolicy(DevVariantRegistry registry, IOptions<BevelOptions> bevel)
    : MatcherPolicy, IEndpointSelectorPolicy
{
    private readonly string _bevelBase = (bevel.Value.PathBase ?? "").TrimEnd('/');

    public override int Order => int.MinValue + 101;

    public bool AppliesToEndpoints(IReadOnlyList<Endpoint> endpoints) =>
        endpoints.Any(static e => e.Metadata.GetMetadata<BevelEndpointMarker>() is not null);

    public async Task ApplyAsync(HttpContext httpContext, CandidateSet candidates)
    {
        if (registry.IsEmpty || !ImagesDevMiddleware.LooksLikeVariantRequest(httpContext.Request))
            return;

        var key = ImagesDevMiddleware.StripBase(httpContext.Request, _bevelBase);
        if (registry.TryGet(key) is not { } variant ||
            !key.EndsWith(variant.Spec.Extension, StringComparison.Ordinal))
            return;

        var hasFallback = await BevelAuthorization.HasFallbackPolicyAsync(httpContext.RequestServices);
        for (var i = 0; i < candidates.Count; i++)
        {
            if (!candidates.IsValidCandidate(i)) continue;
            var endpoint = candidates[i].Endpoint;
            if (endpoint.Metadata.GetMetadata<BevelEndpointMarker>() is null) continue;
            if (endpoint is RouteEndpoint re && re.RoutePattern.Parameters.Count == 0) continue;
            if (BevelGuards.IsGuarded(endpoint, hasFallback)) continue;
            candidates.SetValidity(i, false);
        }
    }
}
