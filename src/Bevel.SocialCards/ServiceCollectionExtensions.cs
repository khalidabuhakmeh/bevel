using Bevel.SocialCards.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.SocialCards;

/// <summary>DI registration.</summary>
public static class BevelSocialCardServiceCollectionExtensions
{
    /// <summary>
    ///     Registers Bevel.SocialCards options and the rendering engine. Calling it more than once keeps one registration and
    ///     applies every <paramref name="configure"/> in order. Options are validated at startup; invalid values fail with
    ///     BEVEL101/BEVEL105.
    /// </summary>
    public static IServiceCollection AddBevelSocialCards(this IServiceCollection services, Action<BevelSocialCardOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<BevelSocialCardOptions>().ValidateOnStart();
        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<BevelSocialCardOptions>, SocialCardOptionsValidator>());
        services.TryAddSingleton(static sp =>
            new SocialCardHtmlEngine(sp.GetRequiredService<IOptions<BevelSocialCardOptions>>().Value.MaxParallelism));
        services.TryAddSingleton<SocialCardUrls>();
        services.TryAddSingleton<SocialCardAssets>();
        services.TryAddSingleton<ISocialCardRenderer>(static sp => new HtmlSocialCardRenderer(
            sp.GetRequiredService<IOptions<BevelSocialCardOptions>>(),
            sp.GetRequiredService<SocialCardHtmlEngine>(),
            sp.GetRequiredService<SocialCardAssets>()));
        services.TryAddSingleton(static sp =>
        {
            var o = sp.GetRequiredService<IOptions<BevelSocialCardOptions>>().Value;
            var env = sp.GetRequiredService<IHostEnvironment>();
            return new SocialCardCache(SocialCardCache.ResolveDirectory(o.CachePath, env.ContentRootPath), o.CacheEnabled,
                sp.GetRequiredService<ILoggerFactory>().CreateLogger<SocialCardCache>());
        });
        services.TryAddSingleton<SocialCardGenerator>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, SocialCardCacheLifetime>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBevelExportStep, SocialCardExportSummaryStep>());
        services.AddBevelDevToolsPanel<SocialCardsDevToolsPanel>();
        return services;
    }

    /// <summary>
    ///     Like <see cref="AddBevelSocialCards(IServiceCollection, Action{BevelSocialCardOptions}?)" />, but
    ///     <paramref name="configure" /> also receives the <see cref="IServiceProvider" />.
    /// </summary>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(-1)]
    public static IServiceCollection AddBevelSocialCards(this IServiceCollection services,
        Action<BevelSocialCardOptions, IServiceProvider> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<BevelSocialCardOptions>().Configure<IServiceProvider>(configure);
        return services.AddBevelSocialCards();
    }
}

internal sealed class SocialCardOptionsValidator(IServiceProvider services) : IValidateOptions<BevelSocialCardOptions>
{
    public ValidateOptionsResult Validate(string? name, BevelSocialCardOptions options)
    {
        var root = services.GetService<IHostEnvironment>()?.ContentRootPath;
        var errors = options.Validate(root);
        if (errors.Count == 0) return ValidateOptionsResult.Success;
        return ValidateOptionsResult.Fail(errors.Select(static e => e.StartsWith("BEVEL101: ", StringComparison.Ordinal)
            ? Diagnostics.Format(Diagnostics.FileNotFound, e["BEVEL101: ".Length..])
            : Diagnostics.Format(Diagnostics.InvalidOptions, e)));
    }
}
