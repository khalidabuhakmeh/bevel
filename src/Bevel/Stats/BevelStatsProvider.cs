using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>The stats blob the prebuild embedded in a data assembly (<see cref="BevelDataStatsAttribute" />).</summary>
/// <param name="Json">The snapshot.</param>
/// <param name="Source">Identity of the data assembly; the same assembly registered twice counts once.</param>
internal sealed record BevelDataBuildStats(string Json, string Source);

/// <summary>Build-time snapshot embedded in the generated code (serialized as JSON).</summary>
internal sealed record BevelStatsSnapshot(
    long DataStepMs,
    List<BevelDatasetStats> Datasets,
    List<BevelWarningStats> Warnings)
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}

internal sealed class BevelStatsProvider(
    BevelEndpointRegistry registry,
    BevelStaticExporter exporter,
    IEnumerable<BevelDataBuildStats> buildStats,
    IEnumerable<BevelDataBuildEnvironment> environments,
    IServiceProvider services,
    IOptions<BevelOptions> options,
    ILoggerFactory loggerFactory)
{
    public async Task<BevelStats> GetAsync(CancellationToken cancellationToken = default,
        BevelExportStats? export = null)
    {
        var datasets = new List<BevelDatasetStats>();
        var warnings = new List<BevelWarningStats>();
        long ms = 0;
        var any = false;
        // One entry per data assembly (identical stats from two assemblies are both real).
        foreach (var blob in buildStats.DistinctBy(static b => b.Source, StringComparer.Ordinal))
        {
            var snapshot = JsonSerializer.Deserialize<BevelStatsSnapshot>(blob.Json, BevelStatsSnapshot.Options);
            if (snapshot is null) continue;
            any = true;
            ms += snapshot.DataStepMs;
            datasets.AddRange(snapshot.Datasets.Select(static d =>
                d with { Removed = d.Removed ?? new Dictionary<string, int>() }));
            warnings.AddRange(snapshot.Warnings);
        }

        await using var scope = services.CreateAsyncScope();
        var routes = await registry.GetRoutesAsync(scope.ServiceProvider, cancellationToken);
        var routeStats = new BevelRouteStats(
            routes.Count(static r => r.IsPage), routes.Count(static r => !r.IsPage),
            routes.Count(static r => r.IsExported), routes.Count(static r => !r.IsExported));
        return new BevelStats(
            environments.Select(static e => e.Name).FirstOrDefault(),
            any ? TimeSpan.FromMilliseconds(ms) : null,
            datasets, warnings, routeStats, export ?? exporter.LastExport);
    }

    /// <summary>Logs the table as one Information message when <see cref="BevelOptions.LogStats" /> is on.</summary>
    public async Task LogIfEnabledAsync(CancellationToken cancellationToken = default, BevelExportStats? export = null)
    {
        if (!options.Value.LogStats) return;
        var logger = loggerFactory.CreateLogger("Bevel");
        try
        {
            var stats = await GetAsync(cancellationToken, export);
            logger.LogInformation("{BevelStats}", stats.ToString());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Bevel could not gather stats.");
        }
    }
}

/// <summary>Logs the stats once after the app has started (skipped in export mode).</summary>
internal sealed class BevelStatsLogger(
    BevelStatsProvider provider,
    IOptions<BevelOptions> options,
    BevelExportRequestProvider export,
    IHostApplicationLifetime lifetime) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.LogStats || export.Request.Enabled) return Task.CompletedTask;
        lifetime.ApplicationStarted.Register(() => provider.LogIfEnabledAsync().GetAwaiter().GetResult());
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
