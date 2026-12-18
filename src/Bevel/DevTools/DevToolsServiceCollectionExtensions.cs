using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bevel;

/// <summary>Registration of Bevel dev tools panels.</summary>
public static class DevToolsServiceCollectionExtensions
{
    /// <summary>
    ///     Registers a dev tools panel. Panels are <em>scoped</em>: Bevel resolves them in a fresh DI scope for every dev
    ///     tools request, so a panel can use scoped services. Registering the same panel type twice has no effect. Panels
    ///     are only ever resolved in Development (never in production or during an export), so registering one is free.
    /// </summary>
    public static IServiceCollection AddBevelDevToolsPanel<TPanel>(this IServiceCollection services)
        where TPanel : class, IBevelDevToolsPanel
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBevelDevToolsPanel, TPanel>());
        return services;
    }

    /// <summary>
    ///     Registers a dev tools toolbar action button. Actions are only ever resolved in Development (never in
    ///     production or during an export). Registering the same action type twice has no effect.
    /// </summary>
    public static IServiceCollection AddBevelDevToolsAction<TAction>(this IServiceCollection services)
        where TAction : class, IBevelDevToolsAction
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBevelDevToolsAction, TAction>());
        return services;
    }
}
