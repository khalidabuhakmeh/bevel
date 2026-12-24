using System.Collections.Concurrent;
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

/// <summary>Per-run timings the prebuild writes next to the app as <c>&lt;AssemblyName&gt;.bevel-timings.json</c> (never compiled).</summary>
internal sealed record BevelTimingsSnapshot(long DataStepMs, List<BevelDatasetTimings> Datasets);

internal sealed record BevelDatasetTimings(string Name, TimeSpan LoadTime, TimeSpan ProcessorTime);

internal sealed class BevelStatsProvider(
    BevelEndpointRegistry registry,
    BevelStaticExporter exporter,
    IEnumerable<BevelDataBuildStats> buildStats,
    IEnumerable<BevelDataBuildEnvironment> environments,
    IServiceProvider services,
    IOptions<BevelOptions> options,
    ILoggerFactory loggerFactory)
{
    private readonly ConcurrentDictionary<string, (BevelStatsSnapshot Stats, BevelTimingsSnapshot Timings)> _live =
        new(StringComparer.Ordinal);

    /// <summary>Replaces build-time stats/timings with fresh in-process live-reload data for the given assembly.</summary>
    internal void UpdateLive(string assemblyFullName, BevelStatsSnapshot stats, BevelTimingsSnapshot timings)
    {
        _live[assemblyFullName] = (stats, timings);
    }

    public async Task<BevelStats> GetAsync(CancellationToken cancellationToken = default,
        BevelExportStats? export = null)
    {
        var datasets = new List<BevelDatasetStats>();
        var warnings = new List<BevelWarningStats>();
        long ms = 0;
        var any = false;
        var timed = false;
        // One entry per data assembly (identical stats from two assemblies are both real).
        foreach (var blob in buildStats.DistinctBy(static b => b.Source, StringComparer.Ordinal))
        {
            BevelStatsSnapshot? snapshot;
            BevelTimingsSnapshot? timings;
            if (_live.TryGetValue(blob.Source, out var live))
            {
                snapshot = live.Stats;
                timings = live.Timings;
                timed = true;
            }
            else
            {
                snapshot = JsonSerializer.Deserialize<BevelStatsSnapshot>(blob.Json, BevelStatsSnapshot.Options);
                timings = ReadTimings(blob.Source);
                if (timings is not null) timed = true;
            }

            if (snapshot is null) continue;
            ms += timings?.DataStepMs ?? snapshot.DataStepMs;
            any = true;
            var byName = timings?.Datasets.GroupBy(static t => t.Name, StringComparer.Ordinal)
                .ToDictionary(static g => g.Key, static g => g.First(), StringComparer.Ordinal);
            datasets.AddRange(snapshot.Datasets.Select(d =>
            {
                var merged = d with { Removed = d.Removed ?? new Dictionary<string, int>() };
                return byName is not null && byName.TryGetValue(d.Name, out var t)
                    ? merged with { LoadTime = t.LoadTime, ProcessorTime = t.ProcessorTime }
                    : merged;
            }));
            warnings.AddRange(snapshot.Warnings);
        }

        await using var scope = services.CreateAsyncScope();
        var routes = await registry.GetRoutesAsync(scope.ServiceProvider, cancellationToken);
        var routeStats = new BevelRouteStats(
            routes.Count(static r => r.IsPage), routes.Count(static r => !r.IsPage),
            routes.Count(static r => r.IsExported), routes.Count(static r => !r.IsExported));
        return new BevelStats(
            environments.Select(static e => e.Name).FirstOrDefault(),
            any && (timed || ms > 0) ? TimeSpan.FromMilliseconds(ms) : null,
            datasets, warnings, routeStats, export ?? exporter.LastExport);
    }

    /// <summary>
    ///     The timings sidecar of a data assembly (<c>Name.bevel-timings.json</c> in the app directory); null when it is
    ///     missing or unreadable, which leaves timings unknown.
    /// </summary>
    private static BevelTimingsSnapshot? ReadTimings(string assemblyFullName)
    {
        try
        {
            var comma = assemblyFullName.IndexOf(',');
            var name = comma < 0 ? assemblyFullName : assemblyFullName[..comma];
            if (name.Length == 0) return null;
            var path = Path.Combine(AppContext.BaseDirectory, name + ".bevel-timings.json");
            return File.Exists(path)
                ? JsonSerializer.Deserialize<BevelTimingsSnapshot>(File.ReadAllText(path), BevelStatsSnapshot.Options)
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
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
