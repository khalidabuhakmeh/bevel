using Microsoft.Extensions.FileSystemGlobbing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace Bevel.Images.Internal;

/// <summary>
///     A source served by Bevel: its physical file (<see cref="Root" /> is the served root it was found under, the asset
///     folder source or the web root; the spelling of <see cref="PhysicalPath" /> below it follows the URL, not the disk), the URL path (<see cref="SitePath" />: no PathBase/query/fragment, each
///     segment percent-encoded, so a file named <c>a#b.png</c> is <c>/a%23b.png</c>) and the same path decoded
///     (<see cref="DecodedPath" />, for file names and output paths).
/// </summary>
internal sealed record ResolvedImageSource(string PhysicalPath, string SitePath, string DecodedPath, string Root = "");

/// <summary>Result of <see cref="ImageSourceResolver.TryResolve" />; <see cref="Error" /> is a formatted BEVEL131 message.</summary>
internal sealed record ImageSourceResult(ResolvedImageSource? Source, string? Error, string? NormalizedPath = null)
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
        if (!TryNormalize(src, pathBase ?? _options.PathBase, out var segments, out var sitePath, out var why, out var literal))
            return Failure(src, why!);

        try
        {
            if (Lookup(sitePath, segments) is { } found) return new ImageSourceResult(found, null);
            // The base was stripped but nothing is served there: the URL may name a real folder that happens to equal the base
            // (the base is stripped at most once, and only ever tried first).
            if (literal is { } lit && Lookup(lit.SitePath, lit.Segments) is { } literalFound) return new ImageSourceResult(literalFound, null);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException or UnauthorizedAccessException
                                       or System.Security.SecurityException)
        {
            // Content supplies the URL: a name or length the platform cannot represent (path too long, reserved or invalid
            // names) is "not served", never a crash.
            return Failure(src, "the path cannot be used on this system", sitePath);
        }

        return Failure(src, "no file with that URL is served from an asset folder (matching its patterns) or wwwroot", sitePath);
    }

    private ResolvedImageSource? Lookup(string sitePath, string[] segments)
    {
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
            if (File.Exists(full)) return new ResolvedImageSource(full, sitePath, decodedPath, folder.Source);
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
                    return new ResolvedImageSource(full, sitePath, decodedPath, webRoot);
            }
        }

        return null;
    }

    private IReadOnlyList<ResolvedAssetFolder> AssetFolders() =>
        _folders ??= BevelAssetFolders.Resolve(_options, Path.GetFullPath(_environment.ContentRootPath),
        [
            _environment.WebRootPath,
            _options.StaticAssetsPath is { Length: > 0 } s
                ? Path.GetFullPath(Path.Combine(_environment.ContentRootPath, s))
                : null
        ]);

    private static ImageSourceResult Failure(string? src, string why, string? normalizedPath = null) =>
        new(null, Diagnostics.Format(Diagnostics.SourceUnresolved,
            $"Cannot use image source '{src}': {why}. Use a site-relative path such as '/images/photo.jpg' that Bevel serves."), normalizedPath);

    private static bool TryNormalize(string? src, string pathBase, out string[] segments, out string sitePath,
        out string? why, out (string[] Segments, string SitePath)? literal)
    {
        literal = null;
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
            {
                literal = ([.. decoded], "/" + string.Join('/', decoded.Select(Uri.EscapeDataString)));
                decoded = decoded.Skip(baseParts.Length).ToList();
            }
        }

        segments = [.. decoded];
        sitePath = "/" + string.Join('/', segments.Select(Uri.EscapeDataString));
        why = null;
        return true;
    }
}
