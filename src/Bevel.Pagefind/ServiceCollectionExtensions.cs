using Bevel.Pagefind.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Bevel.Pagefind;

/// <summary>DI registration.</summary>
public static class BevelPagefindServiceCollectionExtensions
{
    /// <summary>
    ///     Registers Bevel.Pagefind: after a successful export, Pagefind indexes the output. Calling it more than once keeps one
    ///     registration and applies every <paramref name="configure"/> in order. Options are validated at startup; invalid values
    ///     fail with BEVEL117.
    /// </summary>
    public static IServiceCollection AddBevelPagefind(this IServiceCollection services, Action<BevelPagefindOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<BevelPagefindOptions>().ValidateOnStart();
        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<BevelPagefindOptions>, PagefindOptionsValidator>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBevelExportStep, PagefindExportStep>());
        services.TryAddSingleton<IPagefindProcessRunner, PagefindProcessRunner>();
        services.TryAddSingleton<IPagefindIndexRetention, PagefindDevIndex>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<Microsoft.AspNetCore.Hosting.IStartupFilter, PagefindDevIndexStartupFilter>());
        services.TryAddSingleton<IPagefindBinaryResolver, PagefindBinaryResolver>();
        services.AddBevelDevToolsPanel<PagefindDevToolsPanel>();
        return services;
    }
}
