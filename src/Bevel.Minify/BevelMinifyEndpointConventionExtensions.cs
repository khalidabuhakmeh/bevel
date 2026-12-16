using Bevel.Minify;
using Microsoft.AspNetCore.Builder;

namespace Bevel;

/// <summary>Endpoint conventions for Bevel.Minify.</summary>
public static class BevelMinifyEndpointConventionExtensions
{
    /// <summary>Leaves the response of the endpoint (or every endpoint in the group) unminified.</summary>
    /// <typeparam name="TBuilder">The convention builder type.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same builder.</returns>
    public static TBuilder SkipMinification<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Add(static b => b.Metadata.Add(new SkipMinificationAttribute()));
        return builder;
    }
}
