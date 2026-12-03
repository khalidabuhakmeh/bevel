using System.Reflection;

namespace Bevel.SocialCards.Internal;

/// <summary>Loader URLs of the assets embedded in the package.</summary>
internal static class SocialCardPackageAssetUrls
{
    public const string Prefix = "/_card/bevel/";
    public const string BaseCss = "/_card/bevel/social-card.css";
    public const string InterFont = "/_card/bevel/fonts/Inter.woff2";

    public static string StyleCss(string name) => $"{Prefix}styles/{name}/style.css";
}

/// <summary>Serves embedded package resources whose logical name equals the loader path (<c>/_card/bevel/...</c>).</summary>
internal sealed class EmbeddedSocialCardAssetSource : ISocialCardAssetSource
{
    public static EmbeddedSocialCardAssetSource Instance { get; } = new(typeof(EmbeddedSocialCardAssetSource).Assembly);

    private readonly Assembly _assembly;
    private readonly Dictionary<string, SocialCardAsset> _cache = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public EmbeddedSocialCardAssetSource(Assembly assembly) => _assembly = assembly;

    public ValueTask<SocialCardAsset?> TryGetAsync(string path, CancellationToken cancellationToken)
    {
        if (!path.StartsWith(SocialCardPackageAssetUrls.Prefix, StringComparison.Ordinal)) return ValueTask.FromResult<SocialCardAsset?>(null);
        lock (_gate)
        {
            if (_cache.TryGetValue(path, out var hit)) return ValueTask.FromResult<SocialCardAsset?>(hit);
            using var s = _assembly.GetManifestResourceStream(path);
            if (s is null) return ValueTask.FromResult<SocialCardAsset?>(null);
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ValueTask.FromResult<SocialCardAsset?>(_cache[path] = SocialCardAsset.Create(ms.ToArray(), SocialCardContentTypes.For(path)));
        }
    }
}

/// <summary>Asks each source in order; the first hit wins.</summary>
internal sealed class CompositeSocialCardAssetSource(params ISocialCardAssetSource[] sources) : ISocialCardAssetSource
{
    public async ValueTask<SocialCardAsset?> TryGetAsync(string path, CancellationToken cancellationToken)
    {
        foreach (var s in sources)
        {
            var a = await s.TryGetAsync(path, cancellationToken).ConfigureAwait(false);
            if (a is not null) return a;
        }

        return null;
    }
}

/// <summary>Loader URLs for user-configured files.</summary>
internal static class SocialCardAssetUrls
{
    public const string FontPrefix = "/_card/fonts/";

    /// <summary>Loader URL for a font from <see cref="BevelSocialCardOptions.Fonts"/>; map it to the resolved file with <see cref="FileSocialCardAssetSource.Map"/>.</summary>
    public static string ForFont(SocialCardFont font) => FontPrefix + EscapePath(font.Path);

    /// <summary>
    ///     Loader URL for a stylesheet/background path. Every segment is percent-encoded (a <c>/_card/</c> prefix is not
    ///     trusted). Code paths go under <c>/_card/assets/</c> (web root, then content root); card-data paths
    ///     (<paramref name="fromCard"/>) under <c>/_card/web/</c> (web root only). Paths already under <c>/_card/</c> (package
    ///     resources) keep their prefix.
    /// </summary>
    public static string ForAsset(string path, bool fromCard = false)
    {
        var p = path.Replace('\\', '/');
        if (!fromCard && p.StartsWith("/_card/", StringComparison.Ordinal))
        {
            var rest = p["/_card/".Length..];
            if (!SocialCardPathPolicy.HasSafeStructure(rest, allowLeadingSlash: false)) throw Unsafe(path);
            return "/_card/" + SocialCardPathPolicy.EscapePath(rest);
        }

        var rel = p.TrimStart('/');
        if (!SocialCardPathPolicy.HasSafeStructure(rel, allowLeadingSlash: false)) throw Unsafe(path);
        return (fromCard ? FileSocialCardAssetSource.WebOnlyPrefix : FileSocialCardAssetSource.AssetPrefix) + SocialCardPathPolicy.EscapePath(rel);
    }

    private static BevelSocialCardException Unsafe(string path) =>
        new(Diagnostics.InvalidAssetPath, $"The asset path '{SocialCardPathPolicy.Describe(path)}' is not allowed (no '..', drive letters, schemes or control characters).");

    private static string EscapePath(string p) => SocialCardPathPolicy.EscapePath(p);
}
