using Bevel.Images.Internal;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.Images;

/// <summary>DI registration.</summary>
public static class BevelImagesServiceCollectionExtensions
{
    /// <summary>
    ///     Registers Bevel.Images. Calling it more than once keeps one registration and applies every
    ///     <paramref name="configure" /> in order. Options are validated at startup; invalid values fail with BEVEL130.
    /// </summary>
    public static IServiceCollection AddBevelImages(this IServiceCollection services, Action<BevelImagesOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<BevelImagesOptions>().ValidateOnStart();
        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<BevelImagesOptions>, ImagesOptionsValidator>());
        services.TryAddSingleton(sp => new ImageSettingsResolver(sp.GetRequiredService<IOptions<BevelImagesOptions>>().Value));
        services.TryAddSingleton<IImageEncoder>(sp =>
            new MeziantouImageEncoder(sp.GetRequiredService<IOptions<BevelImagesOptions>>().Value.MaxSourcePixels));
        services.TryAddSingleton(sp => new ImageVariantCache(sp.GetRequiredService<IImageEncoder>(),
            sp.GetRequiredService<IWebHostEnvironment>().ContentRootPath,
            sp.GetRequiredService<ILoggerFactory>().CreateLogger("Bevel.Images")));
        services.TryAddSingleton<ImageSourceResolver>();
        services.TryAddSingleton<BevelExportRequestProvider>();
        services.TryAddScoped<BevelExportState>();
        services.TryAddSingleton<BevelExportProgress>();
        services.TryAddScoped<ResponsiveImagePreparer>();
        services.TryAddScoped<IBevelImages, BevelImagesService>();
        services.TryAddScoped<IBevelResponsiveImages, MarkdownResponsiveImages>();
        services.TryAddSingleton<ImageRequirementCollector>();
        services.TryAddSingleton<DevVariantRegistry>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBevelExportFileContributor, ImagesExportContributor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IStartupFilter, ImagesDevStartupFilter>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<Microsoft.AspNetCore.Routing.MatcherPolicy, BevelImageVariantMatcherPolicy>());
        return services;
    }
}
