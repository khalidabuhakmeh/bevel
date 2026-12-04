using Bevel.StructuredData.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Bevel.StructuredData;

/// <summary>DI registration.</summary>
public static class BevelStructuredDataServiceCollectionExtensions
{
    /// <summary>
    ///     Registers Bevel.StructuredData. Calling it more than once keeps one registration and applies every
    ///     <paramref name="configure"/> in order. Options are validated at startup; invalid values fail with BEVEL119.
    /// </summary>
    public static IServiceCollection AddBevelStructuredData(this IServiceCollection services, Action<BevelStructuredDataOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<BevelStructuredDataOptions>().ValidateOnStart();
        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<BevelStructuredDataOptions>, BevelStructuredDataOptionsValidator>());
        services.TryAddSingleton<IExportModeDetector, ExportModeDetector>();
        services.TryAddSingleton<ISiteUrlGuard, SiteUrlGuard>();
        services.TryAddSingleton<StructuredDataLogOnce>();
        services.TryAddSingleton<StructuredDataReport>();
        services.TryAddSingleton<IStructuredDataReport>(sp => sp.GetRequiredService<StructuredDataReport>());
        services.TryAddSingleton<LiveReportService>();
        services.TryAddScoped<IJsonLdDocumentRules, JsonLdDocumentRules>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBevelExportStep, StructuredDataExportStep>());
        services.AddBevelDevToolsPanel<StructuredDataDevToolsPanel>();
        return services;
    }
}
