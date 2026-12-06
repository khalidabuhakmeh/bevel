using System.Globalization;

namespace Bevel.Images.Internal;

/// <summary>Builds <c>{dir}/{name}.{width}w.{hash8}.webp|avif</c> next to the source URL. Never includes the PathBase.</summary>
internal static class VariantPathBuilder
{
    /// <summary>
    ///     Output path relative to the output directory (<c>/</c> separators, no leading slash). The name keeps its case;
    ///     <paramref name="cacheKey" /> contributes its first 8 hex characters.
    /// </summary>
    /// <param name="sourcePath">Normalized, decoded site-relative source path (<see cref="ResolvedImageSource.DecodedPath" />: leading <c>/</c>, no PathBase, query or fragment).</param>
    /// <param name="width">Variant width in pixels.</param>
    /// <param name="cacheKey">Cache key (hex); its first 8 characters are used.</param>
    /// <param name="format">Output format; decides the extension (<c>.webp</c> or <c>.avif</c>).</param>
    public static string Build(string sourcePath, int width, string cacheKey, OutputFormat format = OutputFormat.WebP)
    {
        ArgumentNullException.ThrowIfNull(sourcePath);
        ArgumentNullException.ThrowIfNull(cacheKey);
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (cacheKey.Length < 8 || !IsHex(cacheKey.AsSpan(0, 8)))
            throw new ArgumentException("The cache key must start with 8 hex characters.", nameof(cacheKey));
        if (!sourcePath.StartsWith('/') || sourcePath.EndsWith('/') || sourcePath.Contains('\\') ||
            sourcePath.Contains("//", StringComparison.Ordinal) ||
            sourcePath.Split('/').Any(static s => s is "." or ".."))
            throw new ArgumentException($"'{sourcePath}' is not a normalized site-relative file path.", nameof(sourcePath));

        var rel = sourcePath[1..];
        var slash = rel.LastIndexOf('/');
        var dir = slash < 0 ? "" : rel[..(slash + 1)];
        var file = slash < 0 ? rel : rel[(slash + 1)..];
        var dot = file.LastIndexOf('.');
        var name = dot > 0 ? file[..dot] : file;
        return string.Create(CultureInfo.InvariantCulture,
            $"{dir}{name}.{width}w.{cacheKey[..8].ToLowerInvariant()}{(format == OutputFormat.Avif ? ".avif" : ".webp")}");
    }

    /// <summary>
    ///     Site URL (leading <c>/</c>, no PathBase) of a variant output path: every segment percent-encoded, so <c>#</c>,
    ///     <c>?</c> and <c>%</c> in a file name never act as a fragment, query or escape.
    /// </summary>
    public static string ToUrl(string variantRelPath) =>
        "/" + string.Join('/', variantRelPath.Split('/').Select(Uri.EscapeDataString));

    private static bool IsHex(ReadOnlySpan<char> s)
    {
        foreach (var c in s)
            if (!char.IsAsciiHexDigit(c)) return false;
        return true;
    }
}
