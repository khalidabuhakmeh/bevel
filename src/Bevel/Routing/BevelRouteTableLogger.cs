using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bevel;

/// <summary>Logs one line per Bevel mapping at startup in Development, e.g. <c>/posts/{Slug} → PostPage (4 pages)</c>.</summary>
internal sealed class BevelRouteTableLogger(
    BevelEndpointRegistry registry,
    IHostEnvironment environment,
    BevelExportRequestProvider export,
    IServiceProvider services,
    BevelExportedFileServer fileServer,
    ILogger<BevelRouteTableLogger> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (export.Request.Enabled) return;

        logger.LogInformation("{ServeMode}", fileServer.Describe());
        if (!environment.IsDevelopment()) return;

        await using var scope = services.CreateAsyncScope();
        foreach (var line in await FormatAsync(registry, scope.ServiceProvider, cancellationToken))
            logger.LogInformation("{RouteTableLine}", line);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    /// <summary>One line per mapping: <c>/posts/{Slug} → PostPage · 4 pages · items: BlogPost</c>.</summary>
    internal static async Task<IReadOnlyList<string>> FormatAsync(
        BevelEndpointRegistry registry, IServiceProvider scopedServices, CancellationToken cancellationToken)
    {
        var lines = new List<string>();
        foreach (var reg in registry.Registrations)
        {
            var target = reg.ComponentType?.Name ?? "handler";
            try
            {
                var entries = await reg.ExpandAsync(scopedServices, cancellationToken);
                var pages = $"{entries.Count} page{(entries.Count == 1 ? "" : "s")}";
                lines.Add($"{reg.Pattern} → {target} · {pages} · {Source(reg)}");
            }
            catch (Exception ex)
            {
                lines.Add($"{reg.Pattern} → {target} · pages unavailable ({ex.Message}) · {Source(reg)}");
            }
        }

        return lines;
    }

    private static string Source(BevelEndpointRegistration reg)
    {
        if (reg.Source is not null) return reg.Source;
        return reg.ComponentType is null ? "handler" :
            reg.ItemType is null ? "single page" : $"items: {BevelModelMapping.Name(reg.ItemType)}";
    }
}
