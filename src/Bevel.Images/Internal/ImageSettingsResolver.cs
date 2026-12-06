using Microsoft.Extensions.FileSystemGlobbing;

namespace Bevel.Images.Internal;

/// <summary>Settings for one image after defaults and rules. Component parameters are layered on later.</summary>
internal sealed record ResolvedImageSettings(bool Skip, bool Lossless, int Quality, IReadOnlyList<int> Widths, string Sizes, long MaxSourcePixels,
    bool Avif = false, int AvifQuality = 60);

/// <summary>
///     Resolves defaults, then matching rules in order. Per property, the last matching rule that sets it wins.
///     Globs are matched like core asset folder patterns: Microsoft.Extensions.FileSystemGlobbing, case-insensitive.
/// </summary>
internal sealed class ImageSettingsResolver
{
    private readonly BevelImagesOptions _options;
    private readonly (Matcher Matcher, BevelImageRule Rule)[] _rules;

    public ImageSettingsResolver(BevelImagesOptions options)
    {
        _options = options;
        _rules = options.Rules
            .Select(static e =>
            {
                var m = new Matcher(StringComparison.OrdinalIgnoreCase);
                m.AddInclude(ImagesOptionsValidator.Normalize(e.Glob));
                return (m, e.Rule);
            })
            .ToArray();
    }

    /// <summary>Resolves for a site-relative URL path; query, fragment and a leading slash are ignored.</summary>
    /// <param name="urlPath">Site-relative URL path.</param>
    /// <param name="markdown">True for Markdown images: <c>sizes</c> starts from <c>MarkdownSizes ?? Sizes</c>.</param>
    public ResolvedImageSettings Resolve(string urlPath, bool markdown = false)
    {
        var path = urlPath;
        var cut = path.IndexOfAny(['?', '#']);
        if (cut >= 0) path = path[..cut];
        path = path.Replace('\\', '/').TrimStart('/');

        bool skip = false, lossless = _options.Lossless;
        var quality = _options.Quality;
        var avif = _options.Avif;
        var avifQuality = _options.AvifQuality;
        IEnumerable<int> widths = _options.Widths;
        var sizes = markdown ? _options.MarkdownSizes ?? _options.Sizes : _options.Sizes;

        if (path.Length > 0)
        {
            foreach (var (matcher, rule) in _rules)
            {
                if (!matcher.Match(path).HasMatches) continue;
                if (rule.Skip is { } s) skip = s;
                if (rule.Lossless is { } l) lossless = l;
                if (rule.Quality is { } q) quality = q;
                if (rule.Avif is { } av) avif = av;
                if (rule.AvifQuality is { } aq) avifQuality = aq;
                if (rule.Widths is { Count: > 0 } w) widths = w;
                if (rule.Sizes is { } sz) sizes = sz;
            }
        }

        return new ResolvedImageSettings(skip, lossless, quality, widths.Distinct().Order().ToArray(), sizes, _options.MaxSourcePixels, avif, avifQuality);
    }
}
