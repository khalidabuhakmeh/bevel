namespace Bevel.Images.Internal;

/// <summary>Source image formats the encoder distinguishes.</summary>
internal enum SourceImageFormat
{
    Other,
    Jpeg,
    Png,
    Gif,
    Svg,
    WebP,
    Avif,
}

/// <summary>Why a source is not re-encoded.</summary>
internal enum PassThroughReason
{
    /// <summary>The source is encodable.</summary>
    None,

    /// <summary>Animated GIF, APNG or WebP.</summary>
    Animated,

    /// <summary>SVG is vector and never decoded.</summary>
    Svg,

    /// <summary>Already WebP.</summary>
    AlreadyWebP,

    /// <summary>A format the optimizer does not handle.</summary>
    UnsupportedFormat,

    /// <summary>Over <c>MaxSourcePixels</c> or the decoder resource limits (BEVEL132).</summary>
    TooLarge,

    /// <summary>Header could not be read or decoding failed (BEVEL133).</summary>
    Unreadable,
}

/// <summary>Result of probing a source. Width/height are after EXIF orientation.</summary>
internal sealed record ImageProbe(
    SourceImageFormat Format,
    int Width,
    int Height,
    bool IsAnimated,
    bool HasAlpha,
    PassThroughReason PassThrough = PassThroughReason.None,
    string? Message = null)
{
    /// <summary>True when the source should be served as-is.</summary>
    public bool ShouldPassThrough => PassThrough != PassThroughReason.None;

    /// <summary>The diagnostic code that applies to the pass-through, if any.</summary>
    public string? DiagnosticCode => PassThrough switch
    {
        PassThroughReason.TooLarge => Diagnostics.SourceTooLarge,
        PassThroughReason.Unreadable => Diagnostics.EncodeFailed,
        _ => null,
    };

    public static ImageProbe Failed(PassThroughReason reason, string message,
        SourceImageFormat format = SourceImageFormat.Other) =>
        new(format, 0, 0, false, false, reason, message);
}
