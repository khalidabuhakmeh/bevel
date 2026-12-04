using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>
///     Logs BEVEL127 (where the dev tools are) and BEVEL128 (AllowRemote) once the server has started. Addresses are only
///     known after the server binds, so it reads them in <c>ApplicationStarted</c>. Silent when dev tools are not active
///     and during an export.
/// </summary>
internal sealed class BevelDevToolsLogger(
    IServiceProvider services,
    IHostApplicationLifetime lifetime,
    ILogger<BevelDevToolsLogger> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!DevToolsActivation.IsActive(services)) return Task.CompletedTask;
        lifetime.ApplicationStarted.Register(Log);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    private void Log()
    {
        var bevel = services.GetRequiredService<IOptions<BevelOptions>>().Value;
        var addresses = services.GetService<IServer>()?.Features.Get<IServerAddressesFeature>()?.Addresses ?? [];
        foreach (var url in FormatUrls(addresses, bevel.PathBase, bevel.DevTools.Path).Take(2))
            logger.LogInformation("{Message}", DevToolsDiagnostics.AvailableMessage(url));
        if (bevel.DevTools.AllowRemote)
            logger.LogWarning("{Message}", DevToolsDiagnostics.RemoteAllowedMessage());
    }

    /// <summary>Loopback addresses first; wildcard bindings (<c>0.0.0.0</c>, <c>[::]</c>) become <c>localhost</c>.</summary>
    internal static IReadOnlyList<string> FormatUrls(IEnumerable<string> addresses, string pathBase, string devPath)
    {
        var result = new List<string>();
        foreach (var address in addresses)
        {
            if (!Uri.TryCreate(address.Replace("://*", "://localhost").Replace("://+", "://localhost")
                    .Replace("://[::]", "://localhost").Replace("://0.0.0.0", "://localhost"), UriKind.Absolute,
                    out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                continue;
            var port = uri.IsDefaultPort ? "" : ":" + uri.Port;
            var url = DevToolsUrl.Sanitize($"{uri.Scheme}://{uri.Host}{port}{pathBase}{devPath}");
            if (url is not null && !result.Contains(url)) result.Add(url);
        }

        return result.OrderBy(static u => u.Contains("localhost") || u.Contains("127.0.0.1") || u.Contains("[::1]") ? 0 : 1)
            .ToList();
    }
}
