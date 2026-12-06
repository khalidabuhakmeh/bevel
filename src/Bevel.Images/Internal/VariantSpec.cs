using System.Globalization;

namespace Bevel.Images.Internal;

/// <summary>Output container of a variant.</summary>
internal enum OutputFormat
{
    WebP,
    Avif,
}

/// <summary>One output variant: target width (never upscaled), quality, lossless flag and output format (WebP unless stated).</summary>
internal readonly record struct VariantSpec(int Width, int Quality, bool Lossless, OutputFormat Format = OutputFormat.WebP)
{
    /// <summary>File extension of the output, with the dot.</summary>
    public string Extension => Format == OutputFormat.Avif ? ".avif" : ".webp";

    /// <summary>MIME type of the output.</summary>
    public string ContentType => Format == OutputFormat.Avif ? "image/avif" : "image/webp";

    /// <summary>
    ///     Stable text for cache keys. Quality is irrelevant when lossless. WebP keys are unchanged from before AVIF existed (so
    ///     existing caches stay valid); AVIF keys carry an <c>avif-</c> prefix so the two never share a key.
    /// </summary>
    public string CacheKey
    {
        get
        {
            var core = Lossless
                ? string.Create(CultureInfo.InvariantCulture, $"w{Width}-lossless")
                : string.Create(CultureInfo.InvariantCulture, $"w{Width}-q{Quality}");
            return Format == OutputFormat.Avif ? "avif-" + core : core;
        }
    }
}
