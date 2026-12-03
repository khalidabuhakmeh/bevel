using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.Extensions.FileProviders;

namespace Bevel.SocialCards.Internal;

internal readonly record struct SocialCardViewport(int Width, int Height, double DevicePixelRatio = 1);

/// <summary>Url + SHA-256 (lowercase hex) of an asset served to the engine. <see cref="Sha256"/> null = miss (404).</summary>
internal readonly record struct SocialCardServedAsset(string Url, string? Sha256);

internal sealed record SocialCardRenderOutput(byte[] Png, IReadOnlyList<SocialCardServedAsset> ServedAssets, IReadOnlyList<string> Misses, IReadOnlyList<string>? CssWarnings = null);

internal sealed record SocialCardAsset(byte[] Bytes, string ContentType, string Sha256)
{
    public static SocialCardAsset Create(byte[] bytes, string contentType) =>
        new(bytes, contentType, Convert.ToHexStringLower(SHA256.HashData(bytes)));
}

/// <summary>Resolves loader paths (for example <c>/_card/assets/bg.png</c>) to bytes.</summary>
internal interface ISocialCardAssetSource
{
    ValueTask<SocialCardAsset?> TryGetAsync(string path, CancellationToken cancellationToken);
}

internal static class SocialCardContentTypes
{
    public static string For(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".woff2" => "font/woff2",
        ".woff" => "font/woff",
        ".ttf" => "font/ttf",
        ".otf" => "font/otf",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".svg" => "image/svg+xml",
        ".webp" => "image/webp",
        ".css" => "text/css",
        _ => "application/octet-stream",
    };
}

/// <summary>In-memory assets (tests, embedded resources).</summary>
internal sealed class InMemorySocialCardAssetSource : ISocialCardAssetSource
{
    private readonly Dictionary<string, SocialCardAsset> _assets = new(StringComparer.Ordinal);

    public InMemorySocialCardAssetSource Add(string path, byte[] bytes, string? contentType = null)
    {
        _assets[path] = SocialCardAsset.Create(bytes, contentType ?? SocialCardContentTypes.For(path));
        return this;
    }

    public ValueTask<SocialCardAsset?> TryGetAsync(string path, CancellationToken cancellationToken) =>
        ValueTask.FromResult(_assets.GetValueOrDefault(path));
}

/// <summary>
/// Serves <c>/_card/assets/{path}</c> from the web root file provider, plus explicitly configured
/// path mappings. Bytes and hashes are cached by path + mtime + length.
/// </summary>
internal sealed class FileSocialCardAssetSource : ISocialCardAssetSource
{
    /// <summary>Code-level assets: web root, then content root.</summary>
    public const string AssetPrefix = "/_card/assets/";

    /// <summary>Card-data assets: served from the web root only.</summary>
    public const string WebOnlyPrefix = "/_card/web/";

    private readonly IFileProvider? _webRoot;
    private readonly string? _physicalRoot;
    private readonly string _prefix;
    private readonly Dictionary<string, string> _mappings = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (long Ticks, long Length, SocialCardAsset Asset)> _cache = new(StringComparer.Ordinal);

    public FileSocialCardAssetSource(IFileProvider? webRootFileProvider, string? physicalRoot = null, string prefix = AssetPrefix)
    {
        _webRoot = webRootFileProvider;
        _physicalRoot = physicalRoot;
        _prefix = prefix;
    }

    /// <summary>Maps a loader path to an absolute file path.</summary>
    public FileSocialCardAssetSource Map(string path, string absoluteFilePath)
    {
        _mappings[path] = absoluteFilePath;
        return this;
    }

    public ValueTask<SocialCardAsset?> TryGetAsync(string path, CancellationToken cancellationToken)
    {
        if (_mappings.TryGetValue(path, out var physical))
        {
            var fi = new FileInfo(physical);
            return ValueTask.FromResult(fi.Exists ? Load(physical, fi.LastWriteTimeUtc.Ticks, fi.Length, () => File.ReadAllBytes(physical), path) : null);
        }

        if (_webRoot is not null && path.StartsWith(_prefix, StringComparison.Ordinal))
        {
            // Defense in depth: decode once, validate the decoded path, then contain the real (link-resolved) file in the root.
            var rel = SocialCardPathPolicy.DecodeOnce(path[_prefix.Length..]);
            if (rel is null || !SocialCardPathPolicy.HasSafeStructure(rel, allowLeadingSlash: false)) return ValueTask.FromResult<SocialCardAsset?>(null);
            var file = _webRoot.GetFileInfo(rel);
            if (!file.Exists || file.IsDirectory) return ValueTask.FromResult<SocialCardAsset?>(null);
            if (_physicalRoot is not null && (file.PhysicalPath is not { } phys || !SocialCardPathPolicy.IsInside(_physicalRoot, phys)))
            {
                return ValueTask.FromResult<SocialCardAsset?>(null);
            }

            return ValueTask.FromResult<SocialCardAsset?>(Load(
                _prefix + rel, file.LastModified.UtcTicks, file.Length,
                () => { using var s = file.CreateReadStream(); using var ms = new MemoryStream(); s.CopyTo(ms); return ms.ToArray(); },
                path));
        }

        return ValueTask.FromResult<SocialCardAsset?>(null);
    }

    private SocialCardAsset Load(string key, long ticks, long length, Func<byte[]> read, string path)
    {
        if (_cache.TryGetValue(key, out var hit) && hit.Ticks == ticks && hit.Length == length) return hit.Asset;
        var asset = SocialCardAsset.Create(read(), SocialCardContentTypes.For(path));
        _cache[key] = (ticks, length, asset);
        return asset;
    }
}
