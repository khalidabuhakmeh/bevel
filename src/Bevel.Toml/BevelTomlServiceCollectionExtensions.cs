using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Toml;

/// <summary>DI registration.</summary>
public static class BevelTomlServiceCollectionExtensions
{
    /// <summary>
    ///     Teaches Bevel to read <c>.toml</c> files. Call it from <c>IBevelDataStartup.ConfigureServices</c>.
    ///     Calling it more than once keeps one reader.
    /// </summary>
    public static IServiceCollection AddBevelToml(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddBevelFormat<TomlFormatReader>();
        return services;
    }
}
