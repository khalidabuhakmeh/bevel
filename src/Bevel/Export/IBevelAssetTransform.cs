namespace Bevel;

/// <summary>
///     Transforms copied static assets (from <c>wwwroot</c>, the static assets directory or asset folders) during a
///     static export, before they are hashed and committed. The source file is never modified. Not applied when
///     exporting into the web root. Multiple matching transforms run in registration order, each feeding the next.
/// </summary>
public interface IBevelAssetTransform
{
    /// <summary>Whether this transform applies to the asset at <paramref name="relativePath" />.</summary>
    /// <param name="relativePath">The output path relative to the output directory, using '/' separators.</param>
    bool CanTransform(string relativePath);

    /// <summary>Reads the asset from <paramref name="source" /> and writes the transformed bytes to <paramref name="destination" />.</summary>
    /// <param name="source">The asset (or the previous transform's output).</param>
    /// <param name="destination">Receives the transformed bytes.</param>
    /// <param name="relativePath">The output path relative to the output directory.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    ValueTask TransformAsync(Stream source, Stream destination, string relativePath,
        CancellationToken cancellationToken);
}
