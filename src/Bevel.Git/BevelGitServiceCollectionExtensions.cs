using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bevel.Git;

/// <summary>DI registration.</summary>
public static class BevelGitServiceCollectionExtensions
{
    /// <summary>
    ///     Adds <see cref="IGitHistory" />, which reads dates and contributors from the <c>git</c> CLI. Call it from
    ///     <c>IBevelDataStartup.ConfigureServices</c>. Calling it more than once keeps one service and applies every
    ///     <paramref name="configure" /> in order.
    /// </summary>
    public static IServiceCollection AddBevelGit(this IServiceCollection services, Action<BevelGitOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions();
        if (configure is not null) services.Configure(configure);
        services.TryAddSingleton<IGitHistory, GitHistory>();
        return services;
    }
}
