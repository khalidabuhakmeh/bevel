using Microsoft.Extensions.Hosting;

namespace Bevel.SocialCards.Internal;

/// <summary>Saves the cache index when a dev server stops.</summary>
internal sealed class SocialCardCacheLifetime(SocialCardCache cache) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken)
    {
        cache.Flush();
        return Task.CompletedTask;
    }
}
