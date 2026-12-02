using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Csv;

/// <summary>DI registration.</summary>
public static class BevelCsvServiceCollectionExtensions
{
    /// <summary>
    ///     Teaches Bevel to read <c>.csv</c> and <c>.tsv</c> files. Call it from <c>IBevelDataStartup.ConfigureServices</c>.
    ///     Calling it more than once keeps one reader and applies every <paramref name="configure"/> in order.
    /// </summary>
    public static IServiceCollection AddBevelCsv(this IServiceCollection services, Action<BevelCsvOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions();
        if (configure is not null) services.Configure(configure);
        services.AddBevelFormat<CsvFormatReader>();
        return services;
    }
}
