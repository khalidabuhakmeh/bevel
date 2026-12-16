using Microsoft.AspNetCore.Builder;

namespace Bevel.Minify;

/// <summary>Convention builder over every endpoint created by <c>MapMinifiedAssets</c>.</summary>
public sealed class BevelMinifiedAssetsBuilder : IEndpointConventionBuilder
{
    private readonly IReadOnlyList<RouteHandlerBuilder> _builders;

    internal BevelMinifiedAssetsBuilder(IReadOnlyList<RouteHandlerBuilder> builders, IReadOnlyList<string> routes)
    {
        _builders = builders;
        Routes = routes;
    }

    /// <summary>The mapped routes, sorted by source path.</summary>
    public IReadOnlyList<string> Routes { get; }

    /// <inheritdoc />
    public void Add(Action<EndpointBuilder> convention)
    {
        foreach (var b in _builders) b.Add(convention);
    }

    /// <inheritdoc />
    public void Finally(Action<EndpointBuilder> finallyConvention)
    {
        foreach (var b in _builders) b.Finally(finallyConvention);
    }
}
