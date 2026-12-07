using Bevel.Markdown.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Bevel.Markdown;

/// <summary>DI registration.</summary>
public static class BevelMarkdownServiceCollectionExtensions
{
    /// <summary>
    ///     Registers <see cref="IBevelMarkdown"/> (singleton) and <see cref="IBevelMarkdownRenderer"/> (scoped). Call it from <c>IBevelDataStartup.ConfigureServices</c> (processors)
    ///     and <c>Program.cs</c> (components). Calling it more than once keeps one registration and applies every
    ///     <paramref name="configure"/> in order.
    /// </summary>
    public static IServiceCollection AddBevelMarkdown(this IServiceCollection services, Action<BevelMarkdownOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions();
        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.TryAddSingleton<BevelMarkdownMarker>();
        services.TryAddSingleton<ComponentRegistry>(static sp =>
            new ComponentRegistry(sp.GetRequiredService<IOptions<BevelMarkdownOptions>>().Value));
        // Same registry singleton the MarkdownComponentSlot injects.
        services.TryAddSingleton<IBevelMarkdown>(static sp =>
            new BevelMarkdown(sp.GetRequiredService<IOptions<BevelMarkdownOptions>>().Value, sp.GetRequiredService<ComponentRegistry>()));
        services.TryAddScoped<IBevelMarkdownRenderer, BevelMarkdownRenderer>();
        return services;
    }
}
