namespace Bevel.Images.Internal;

/// <summary>Outcome of <see cref="IImageEncoder.EncodeAsync"/>.</summary>
internal sealed record EncodeResult(
    bool Encoded,
    int Width,
    int Height,
    PassThroughReason PassThrough = PassThroughReason.None,
    string? Message = null)
{
    public string? DiagnosticCode => PassThrough switch
    {
        PassThroughReason.TooLarge => Diagnostics.SourceTooLarge,
        PassThroughReason.Unreadable => Diagnostics.EncodeFailed,
        _ => null,
    };
}

/// <summary>Probes sources and encodes WebP and AVIF variants. Implementations must not throw for bad input.</summary>
internal interface IImageEncoder
{
    /// <summary>Stable identity of encoder package version and settings; part of the cache key.</summary>
    string EncoderVersion { get; }

    /// <summary>
    /// Identity used in the cache key of <paramref name="format"/>. Defaults to <see cref="EncoderVersion"/>; an encoder whose
    /// AVIF settings are not part of <see cref="EncoderVersion"/> overrides it so those settings re-key AVIF entries only
    /// (WebP keys and cached files stay valid).
    /// </summary>
    string EncoderVersionFor(OutputFormat format) => EncoderVersion;

    /// <summary>Reads format, oriented size, animation and alpha. Never decodes SVG. Does not throw for bad input.</summary>
    /// <param name="source">Readable stream; a seekable stream is read from its current position and restored, a non-seekable one is buffered up to a 128 MiB cap and the stream is not disposed.</param>
    /// <param name="fileName">Optional name or path used for SVG detection by extension.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<ImageProbe> ProbeAsync(Stream source, string? fileName = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Encodes one variant to <paramref name="output"/>. On pass-through (animated, SVG, WebP, too large, decode failure)
    /// nothing is written and the result says why. Cancellation throws <see cref="OperationCanceledException"/>.
    /// </summary>
    Task<EncodeResult> EncodeAsync(Stream source, VariantSpec spec, Stream output, string? fileName = null,
        CancellationToken cancellationToken = default);
}
