using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>
///     Forces <see cref="BevelOptions" /> validation (<c>BEVEL137</c>) when the host starts. Reads
///     <see cref="IOptions{TOptions}.Value" />, the same cached instance everything else uses, so the configure callback
///     still runs exactly once. (<c>ValidateOnStart</c> resolves through <c>IOptionsMonitor</c>, which has its own cache.)
/// </summary>
internal sealed class BevelOptionsStartupValidator(IOptions<BevelOptions> options) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _ = options.Value; // throws OptionsValidationException when invalid
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
