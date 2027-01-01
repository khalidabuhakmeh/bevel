using System.Collections.Concurrent;

namespace Bevel.Images.Internal;

/// <summary>What the dev middleware needs to serve one variant: the source file, the exact encode spec and the source's site URL (no PathBase) for the fallback redirect.</summary>
internal sealed record DevVariant(string SourcePath, VariantSpec Spec, string CacheKey, string SourceUrl);

/// <summary>
///     Singleton filled by <c>&lt;BevelImage&gt;</c> while rendering in dev. Maps a variant output path
///     (<c>dir/name.480w.hash8.webp</c>, decoded, no PathBase, no leading slash) to its source and spec. Only variants the
///     component actually listed in <c>srcset</c> are registered, so the middleware serves nothing else.
/// </summary>
internal sealed class DevVariantRegistry
{
    private readonly ConcurrentDictionary<string, DevVariant> _variants = new(StringComparer.Ordinal);

    public int Count => _variants.Count;

    public bool IsEmpty => _variants.IsEmpty;

    /// <summary>Registers (or replaces) a variant. The hash in the path covers source and settings, so a repeat is identical.</summary>
    public void Register(string variantRelPath, string sourcePath, VariantSpec spec, string cacheKey, string sourceUrl)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(variantRelPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        _variants[Normalize(variantRelPath)] = new DevVariant(sourcePath, spec, cacheKey, sourceUrl);
    }

    /// <summary>Looks up by decoded request path (leading slash optional). Null when the path was never registered.</summary>
    public DevVariant? TryGet(string variantPath) =>
        _variants.TryGetValue(Normalize(variantPath), out var v) ? v : null;

    public void Clear() => _variants.Clear();

    private static string Normalize(string path) => path.TrimStart('/');
}
