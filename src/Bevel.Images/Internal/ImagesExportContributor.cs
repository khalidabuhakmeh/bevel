using Microsoft.Extensions.Logging;

namespace Bevel.Images.Internal;

/// <summary>
///     Adds every variant the pages used to the export, from the cache. It never encodes: rendering already did, so the
///     HTML and the files agree. Ownership and collision detection come from core's pre-commit contributor path
///     (collision checks, journal, manifest ownership, hash verification, stale cleanup); the contributor only
///     translates core's collision failure into BEVEL135.
/// </summary>
internal sealed class ImagesExportContributor(
    ImageRequirementCollector collector,
    ImageVariantCache cache,
    BevelExportState exportState,
    ILogger<ImagesExportContributor> logger) : IBevelExportFileContributor
{
    public ValueTask ContributeAsync(BevelExportContributionContext context, CancellationToken cancellationToken)
    {
        var run = exportState.Run ?? throw new InvalidOperationException(
            "Bevel.Images: the export contributor ran outside an export run (BevelExportState.Run is not set).");
        // Release this run's entries in finally; other (concurrent) exports are untouched.
        try
        {
            var snapshot = collector.Snapshot(run);
            long variantBytes = 0, sourceBytes = 0;
            foreach (var (rel, variant) in snapshot)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!File.Exists(variant.CachePath))
                    throw new ImageDiagnosticException(Diagnostics.EncodeFailed,
                        $"The encoded variant for '{rel}' was deleted from the image cache ({variant.CachePath}) while the export was running, so it cannot be written. Run the export again; do not clear 'obj/bevel-images' during an export.");

                context.Add(rel, variant.CachePath, rel.EndsWith(".avif", StringComparison.Ordinal) ? "image/avif" : "image/webp", static collision =>
                    new ImageDiagnosticException(Diagnostics.VariantPathCollision,
                        $"Image variant path '{collision.Path}' collides with the {collision.FirstOwner}. Rename the source image or the colliding file.",
                        collision));

                variantBytes += new FileInfo(variant.CachePath).Length;
                sourceBytes += variant.SourceBytes;
            }

            if (snapshot.Count > 0)
                logger.LogInformation(
                    "Bevel.Images: {Variants} variants exported ({Hits} cache hits, {Encodes} encodes this process); {Bytes} bytes written, {Saved} bytes smaller than serving the originals.",
                    snapshot.Count, cache.HitCount, cache.EncodeCount, variantBytes, sourceBytes - variantBytes);
        }
        finally
        {
            collector.Reset(run);
        }

        return ValueTask.CompletedTask;
    }
}
