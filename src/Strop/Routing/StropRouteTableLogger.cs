using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Strop;

/// <summary>Logs one line per Strop mapping at startup in Development, e.g. <c>/posts/{Slug} → PostPage (4 pages)</c>.</summary>
internal sealed class StropRouteTableLogger(
    StropEndpointRegistry registry,
    IHostEnvironment environment,
    StropExportRequestProvider export,
    IServiceProvider services,
    StropExportedFileServer fileServer,
    ILogger<StropRouteTableLogger> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (export.Request.Enabled)
        {
            return;
        }

        logger.LogInformation("{ServeMode}", fileServer.Describe());
        if (!environment.IsDevelopment())
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        foreach (var line in await FormatAsync(registry, scope.ServiceProvider, cancellationToken))
        {
            logger.LogInformation("{RouteTableLine}", line);
        }
    }

    /// <summary>One line per mapping: <c>/posts/{Slug} → PostPage · 4 pages · items: BlogPost</c>.</summary>
    internal static async Task<IReadOnlyList<string>> FormatAsync(
        StropEndpointRegistry registry, IServiceProvider scopedServices, CancellationToken cancellationToken)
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

    private static string Source(StropEndpointRegistration reg)
    {
        if (reg.Source is not null)
        {
            return reg.Source;
        }
        return reg.ComponentType is null ? "handler" : reg.ItemType is null ? "single page" : $"items: {StropModelMapping.Name(reg.ItemType)}";
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
