using Microsoft.Extensions.FileSystemGlobbing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace Bevel.Images.Internal;

/// <summary>
///     A source served by Bevel: its physical file, the URL path (<see cref="SitePath" />: no PathBase/query/fragment, each
///     segment percent-encoded, so a file named <c>a#b.png</c> is <c>/a%23b.png</c>) and the same path decoded
///     (<see cref="DecodedPath" />, for file names and output paths).
/// </summary>
internal sealed record ResolvedImageSource(string PhysicalPath, string SitePath, string DecodedPath);

/// <summary>Result of <see cref="ImageSourceResolver.TryResolve" />; <see cref="Error" /> is a formatted BEVEL131 message.</summary>
internal sealed record ImageSourceResult(ResolvedImageSource? Source, string? Error)
{
    public bool Success => Source is not null;
}

/// <summary>
///     Maps a site-relative <c>Src</c> to a physical file Bevel serves: <see cref="BevelOptions.AssetFolders" />
///     first (patterns govern; no links below the source folder, the source root itself may be a link), then
///     wwwroot through <see cref="IWebHostEnvironment.WebRootFileProvider" /> (physical, inside the web root, no links
///     below it). Failures are BEVEL131; the caller decides error (export) or warning (dev).
/// </summary>
internal sealed class ImageSourceResolver
{
    private readonly IWebHostEnvironment _environment;
    private readonly BevelOptions _options;
    private IReadOnlyList<ResolvedAssetFolder>? _folders;

    public ImageSourceResolver(IOptions<BevelOptions> options, IWebHostEnvironment environment)
    {
        _options = options.Value;
        _environment = environment;
    }

    /// <summary>Throws <see cref="ImageDiagnosticException" /> (BEVEL131) when unresolvable.</summary>
    public ResolvedImageSource Resolve(string? src, string? pathBase = null)
    {
        var result = TryResolve(src, pathBase);
        return result.Source ?? throw new ImageDiagnosticException(Diagnostics.SourceUnresolved, result.Error!, formatted: true);
    }

    public ImageSourceResult TryResolve(string? src, string? pathBase = null)
    {
        if (!TryNormalize(src, pathBase ?? _options.PathBase, out var segments, out var sitePath, out var why))
            return Failure(src, why!);

        var rel = string.Join('/', segments);
        var decodedPath = "/" + rel;
        foreach (var folder in AssetFolders().OrderByDescending(static f => f.Prefix.Length))
        {
            var prefix = folder.Prefix;
            if (prefix.Length > 0 && !decodedPath.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase)) continue;
            var inner = prefix.Length == 0 ? rel : decodedPath[(prefix.Length + 1)..];
            if (inner.Length == 0 || inner.Split('/').Any(static s => s.StartsWith('.'))) continue;
            if (!folder.Matcher.Match(inner).HasMatches || !folder.IsSafeFile(inner)) continue;
            var full = Path.GetFullPath(Path.Combine(folder.Source, inner.Replace('/', Path.DirectorySeparatorChar)));
            if (File.Exists(full)) return new ImageSourceResult(new ResolvedImageSource(full, sitePath, decodedPath), null);
        }

        var webRoot = _environment.WebRootPath;
        if (!string.IsNullOrEmpty(webRoot) && _environment.WebRootFileProvider is { } provider)
        {
            var info = provider.GetFileInfo(rel);
            if (info.Exists && !info.IsDirectory && info.PhysicalPath is { Length: > 0 } physical)
            {
                var full = Path.GetFullPath(physical);
                if (BevelOutputSafety.IsSameOrUnder(webRoot, full) && !string.Equals(Path.GetFullPath(webRoot).TrimEnd(Path.DirectorySeparatorChar), full, StringComparison.OrdinalIgnoreCase) &&
                    !BevelOutputSafety.PassesThroughLink(webRoot, full) && File.Exists(full))
                    return new ImageSourceResult(new ResolvedImageSource(full, sitePath, decodedPath), null);
            }
        }

        return Failure(src, "no file with that URL is served from an asset folder (matching its patterns) or wwwroot");
    }

    private IReadOnlyList<ResolvedAssetFolder> AssetFolders() =>
        _folders ??= BevelAssetFolders.Resolve(_options, Path.GetFullPath(_environment.ContentRootPath),
        [
            _environment.WebRootPath,
            _options.StaticAssetsPath is { Length: > 0 } s
                ? Path.GetFullPath(Path.Combine(_environment.ContentRootPath, s))
                : null
        ]);

    private static ImageSourceResult Failure(string? src, string why) =>
        new(null, Diagnostics.Format(Diagnostics.SourceUnresolved,
            $"Cannot use image source '{src}': {why}. Use a site-relative path such as '/images/photo.jpg' that Bevel serves."));

    private static bool TryNormalize(string? src, string pathBase, out string[] segments, out string sitePath,
        out string? why)
    {
        segments = [];
        sitePath = "";
        if (string.IsNullOrWhiteSpace(src)) { why = "the source is empty"; return false; }
        src = src.Trim();
        if (src.StartsWith("//", StringComparison.Ordinal) || src.Contains('\\') ||
            src.Contains("://", StringComparison.Ordinal) || src.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        { why = "external, protocol-relative and data URLs are not processed"; return false; }
        if (!src.StartsWith('/')) { why = "the source must start with '/'"; return false; }

        var cut = src.IndexOfAny(['?', '#']);
        var path = cut < 0 ? src : src[..cut];
        var parts = path[1..].Split('/');
        var decoded = new List<string>(parts.Length);
        foreach (var part in parts)
        {
            string d;
            try { d = Uri.UnescapeDataString(part); }
            catch (UriFormatException) { why = "the path is not valid percent-encoding"; return false; }
            if (d.Length == 0 || d is "." or ".." || d.IndexOfAny(['/', '\\', '\0', ':']) >= 0 || d.Any(char.IsControl))
            { why = "the path has empty, traversal or invalid segments"; return false; }
            decoded.Add(d);
        }

        // Strip the PathBase (whole segments, case-insensitive) when the URL starts with it.
        if (pathBase.Length > 0)
        {
            var baseParts = pathBase.Trim('/').Split('/');
            if (decoded.Count > baseParts.Length &&
                baseParts.Select((b, i) => string.Equals(b, decoded[i], StringComparison.OrdinalIgnoreCase)).All(static x => x))
                decoded = decoded.Skip(baseParts.Length).ToList();
        }

        segments = [.. decoded];
        sitePath = "/" + string.Join('/', segments.Select(Uri.EscapeDataString));
        why = null;
        return true;
    }
}
