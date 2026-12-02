using Bevel.Csv;
using Bevel.Toml;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Formats;

/// <summary>DI registration for every optional format package.</summary>
public static class BevelFormatsServiceCollectionExtensions
{
    /// <summary>
    ///     Registers the CSV/TSV and TOML readers (<c>AddBevelCsv</c> and <c>AddBevelToml</c>). Call it from
    ///     <c>IBevelDataStartup.ConfigureServices</c>. It is safe to call after <c>AddBevelCsv</c> or <c>AddBevelToml</c>:
    ///     each reader is registered once and every <paramref name="csv"/> callback is applied in order.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="csv">Optional CSV options.</param>
    public static IServiceCollection AddBevelFormats(this IServiceCollection services, Action<BevelCsvOptions>? csv = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddBevelCsv(csv);
        services.AddBevelToml();
        return services;
    }
}
