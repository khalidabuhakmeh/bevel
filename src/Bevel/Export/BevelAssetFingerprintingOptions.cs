namespace Bevel;

/// <summary>
///     Options for opt-in production asset content-hash fingerprinting (<c>{name}.{hash}.{ext}</c>).
///     Disabled by default and never active in Development or when <see cref="BevelOptions.IsDevelopment" /> is <c>true</c>.
/// </summary>
public sealed class BevelAssetFingerprintingOptions
{
    /// <summary>
    ///     Enables content-hash fingerprinting during static export and manifest-backed link resolution in non-Development
    ///     live serving. Default: <c>false</c> (opt-in).
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    ///     Number of lowercase hex SHA-256 characters appended to fingerprinted asset file names.
    ///     Must be between <c>6</c> and <c>32</c> inclusive. Default: <c>8</c>.
    /// </summary>
    public int HashLength { get; set; } = 8;

    /// <summary>
    ///     Rewrites local <c>url(...)</c> references inside fingerprinted CSS files using the hashed paths of non-CSS assets
    ///     before hashing the CSS file itself, so font or image updates also update the stylesheet hash. Default: <c>true</c>.
    /// </summary>
    public bool RewriteCssUrls { get; set; } = true;

    /// <summary>
    ///     Writes both the original unfingerprinted file and the fingerprinted copy during exports to a separate
    ///     <see cref="BevelOptions.OutputPath" />. Ignored for in-place <c>wwwroot</c> exports, where hand-written source
    ///     files are already left untouched on disk. Default: <c>false</c>.
    /// </summary>
    public bool KeepUnfingerprinted { get; set; }

    /// <summary>
    ///     Glob patterns for static assets to fingerprint (relative to the output directory, matching with <c>/</c>).
    ///     Defaults to CSS, JavaScript, and font files so well-known, social, and feed URLs remain stable.
    /// </summary>
    public IList<string> Include { get; } = new List<string>
    {
        "**/*.css", "**/*.js", "**/*.mjs", "**/*.woff2", "**/*.woff"
    };

    /// <summary>
    ///     Glob patterns for static assets excluded from fingerprinting even if they match <see cref="Include" /> or
    ///     carry <see cref="BevelFingerprintAssetMetadata" />.
    /// </summary>
    public IList<string> Exclude { get; } = new List<string>
    {
        "sw.js", "service-worker.js", "pagefind/**", ".well-known/**"
    };

    internal void Validate(List<string> failures)
    {
        if (HashLength is < 6 or > 32)
            failures.Add(
                $"BevelOptions.Fingerprinting.HashLength must be between 6 and 32 (was {HashLength}).");

        ValidateGlobs(Include, "Include", failures);
        ValidateGlobs(Exclude, "Exclude", failures);
    }

    private static void ValidateGlobs(IList<string> globs, string propertyName, List<string> failures)
    {
        for (var i = 0; i < globs.Count; i++)
        {
            var raw = globs[i];
            var p = raw?.Trim().Replace('\\', '/');
            if (string.IsNullOrEmpty(p) || p.StartsWith('/') || p.Split('/').Any(static s => s == ".."))
                failures.Add(
                    $"BevelOptions.Fingerprinting.{propertyName}[{i}] ('{raw}') must be a non-empty glob relative to the output, without a leading '/' or '..'.");
        }
    }
}
