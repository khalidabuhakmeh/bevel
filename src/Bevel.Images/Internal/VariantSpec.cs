using System.Globalization;

namespace Bevel.Images.Internal;

/// <summary>One output variant: target width (never upscaled), WebP quality and lossless flag.</summary>
internal readonly record struct VariantSpec(int Width, int Quality, bool Lossless)
{
    /// <summary>Stable text for cache keys. Quality is irrelevant when lossless.</summary>
    public string CacheKey => Lossless
        ? string.Create(CultureInfo.InvariantCulture, $"w{Width}-lossless")
        : string.Create(CultureInfo.InvariantCulture, $"w{Width}-q{Quality}");
}
