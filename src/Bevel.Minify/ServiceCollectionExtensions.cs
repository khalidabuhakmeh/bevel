using Bevel.Minify.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Bevel.Minify;

/// <summary>Registers Bevel.Minify services.</summary>
public static class BevelMinifyServiceCollectionExtensions
{
    /// <summary>Adds HTML/CSS/JS minification. Safe to call more than once.</summary>
    public static IServiceCollection AddBevelMinify(this IServiceCollection services,
        Action<BevelMinifyOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<BevelMinifyOptions>().ValidateOnStart();
        if (configure is not null) services.Configure(configure);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<BevelMinifyOptions>, BevelMinifyOptionsValidator>());
        services.TryAddSingleton<MinifyActivation>();
        services.TryAddSingleton(sp => new ExcludeMatcher(sp.GetRequiredService<IOptions<BevelMinifyOptions>>().Value.Exclude));
        services.TryAddSingleton<IBevelMinifier, NUglifyMinifier>();
        services.TryAddSingleton<MinifiedFileCache>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBevelOutputTransform, MinifyOutputTransform>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBevelAssetTransform, MinifyAssetTransform>());
        return services;
    }
}
