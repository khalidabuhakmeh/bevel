using System.Globalization;
using Microsoft.Extensions.Logging;

namespace Bevel.SocialCards.Internal;

/// <summary>
///     After a successful export: logs <c>Social cards: N generated, M skipped (X.Xs)</c> at Information, then saves the cache
///     index and prunes entries and blobs the export did not use. Writes no output files.
/// </summary>
internal sealed class SocialCardExportSummaryStep(SocialCardGenerator generator, SocialCardCache cache, ILogger<SocialCardExportSummaryStep> logger) : IBevelExportStep
{
    public Task RunAsync(BevelExportContext context, CancellationToken cancellationToken)
    {
        var (generated, skipped, elapsed) = generator.TakeCounts();
        if (generated + skipped > 0)
        {
            logger.LogInformation(Diagnostics.SummaryEvent, "{Summary}", Summary(generated, skipped, elapsed));
        }

        cache.Flush(prune: true);
        return Task.CompletedTask;
    }

    public static string Summary(long generated, long skipped, TimeSpan elapsed) =>
        string.Create(CultureInfo.InvariantCulture, $"Social cards: {generated} generated, {skipped} skipped ({elapsed.TotalSeconds:0.0}s)");
}
