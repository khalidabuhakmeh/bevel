using System.Net;
using System.Globalization;
using Microsoft.Extensions.Logging;

namespace Bevel.Images.Internal;

/// <summary>
///     Rewrites <c>&lt;img data-bevel-image&gt;</c> tags into <see cref="ImageMarkupWriter" /> output. A small tokenizer finds tags
///     (case-insensitive names; quoted, unquoted and valueless attributes; <c>&gt;</c> and <c>/&gt;</c>) and skips comments and the
///     content of <c>script</c>, <c>style</c>, <c>pre</c>, <c>code</c> and <c>textarea</c>. Everything outside a replaced tag is copied
///     byte for byte. Source URLs go to <see cref="IBevelImages" /> unchanged, so the resolver's one PathBase-stripping rule applies.
/// </summary>
internal static class MarkedImageRewriter
{
    private const string Marker = "data-bevel-image";

    private static readonly string[] RawText = ["script", "style", "pre", "code", "textarea"];

    private readonly record struct Attr(string Name, string? Value, int Start, int End);

    private readonly record struct ImageKey(string Src, string? Dark, string? Sizes, string? Widths);

    public static async ValueTask<string> RewriteAsync(IBevelImages images, ILogger logger, string html, BevelHtmlRewriteOptions options,
        CancellationToken ct)
    {
        if (!html.Contains(Marker, StringComparison.OrdinalIgnoreCase)) return html;

        var sb = new System.Text.StringBuilder(html.Length + 256);
        var cache = new Dictionary<ImageKey, BevelPreparedImage>();
        var copied = 0;
        var i = 0;
        while (i < html.Length)
        {
            var lt = html.IndexOf('<', i);
            if (lt < 0) break;
            if (string.CompareOrdinal(html, lt, "<!--", 0, 4) == 0)
            {
                var close = html.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                i = close < 0 ? html.Length : close + 3;
                continue;
            }

            if (lt + 1 >= html.Length) break;
            var c = html[lt + 1];
            if (c == '/' || c == '!' || c == '?')
            {
                var gt = html.IndexOf('>', lt + 1);
                i = gt < 0 ? html.Length : gt + 1;
                continue;
            }

            if (!char.IsAsciiLetter(c)) { i = lt + 1; continue; }

            var nameEnd = lt + 1;
            while (nameEnd < html.Length && !IsNameEnd(html[nameEnd])) nameEnd++;
            var name = html.AsSpan(lt + 1, nameEnd - lt - 1);
            var attrs = new List<Attr>();
            var end = ParseAttributes(html, nameEnd, attrs);
            if (end < 0) break; // unterminated tag: the rest is literal

            if (name.Equals("img", StringComparison.OrdinalIgnoreCase) &&
                attrs.Any(static a => a.Name.Equals(Marker, StringComparison.OrdinalIgnoreCase)))
            {
                ct.ThrowIfCancellationRequested();
                var replacement = await RewriteTagAsync(images, logger, html, lt, end, attrs, options, cache, ct).ConfigureAwait(false);
                if (replacement is not null)
                {
                    sb.Append(html, copied, lt - copied).Append(replacement);
                    copied = end;
                }

                i = end;
                continue;
            }

            i = end;
            foreach (var raw in RawText)
            {
                if (!name.Equals(raw, StringComparison.OrdinalIgnoreCase)) continue;
                i = FindEndTag(html, raw, i);
                break;
            }
        }

        if (copied == 0) return html;
        return sb.Append(html, copied, html.Length - copied).ToString();
    }

    /// <summary>Index of the next <c>&lt;/name</c> that is followed by whitespace, <c>/</c> or <c>&gt;</c> (never a longer name such as <c>&lt;/scripture</c>); the end of the text when there is none.</summary>
    private static int FindEndTag(string html, string name, int from)
    {
        var token = "</" + name;
        var at = from;
        while (at < html.Length)
        {
            var found = html.IndexOf(token, at, StringComparison.OrdinalIgnoreCase);
            if (found < 0) return html.Length;
            var after = found + token.Length;
            if (after >= html.Length || IsNameEnd(html[after])) return found;
            at = after;
        }

        return html.Length;
    }

    private static bool IsNameEnd(char c) => char.IsWhiteSpace(c) || c is '/' or '>';

    /// <summary>Parses attributes from <paramref name="pos" />; returns the index after the closing <c>&gt;</c>, or -1 when the tag never ends.</summary>
    private static int ParseAttributes(string s, int pos, List<Attr> attrs)
    {
        var i = pos;
        while (true)
        {
            var wsStart = i;
            while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == '/')) i++;
            if (i >= s.Length) return -1;
            if (s[i] == '>') return i + 1;

            var nameStart = i;
            // A leading '=' is part of the name per the HTML spec; consume it so the loop always advances.
            i++;
            while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] is not ('=' or '>' or '/')) i++;
            var name = s[nameStart..i];
            var j = i;
            while (j < s.Length && char.IsWhiteSpace(s[j])) j++;
            string? value = null;
            if (j < s.Length && s[j] == '=')
            {
                j++;
                while (j < s.Length && char.IsWhiteSpace(s[j])) j++;
                if (j >= s.Length) return -1;
                if (s[j] is '"' or '\'')
                {
                    var q = s.IndexOf(s[j], j + 1);
                    if (q < 0) return -1;
                    value = WebUtility.HtmlDecode(s[(j + 1)..q]);
                    i = q + 1;
                }
                else
                {
                    var vs = j;
                    while (j < s.Length && !char.IsWhiteSpace(s[j]) && s[j] != '>') j++;
                    value = WebUtility.HtmlDecode(s[vs..j]);
                    i = j;
                }
            }

            attrs.Add(new Attr(name, value, wsStart, i));
        }
    }

    private static async ValueTask<string?> RewriteTagAsync(IBevelImages images, ILogger logger, string html, int start, int end, List<Attr> attrs,
        BevelHtmlRewriteOptions options, Dictionary<ImageKey, BevelPreparedImage> cache, CancellationToken ct)
    {
        string? Get(string n) => attrs.FirstOrDefault(a => a.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) is { Name: not null } a ? a.Value ?? "" : null;
        bool Has(string n) => attrs.Any(a => a.Name.Equals(n, StringComparison.OrdinalIgnoreCase));

        void Malformed(string why) => logger.LogWarning("{Message}", Diagnostics.FormatAs("warning", Diagnostics.MalformedMarker,
            $"Malformed image marker ({why}); the tag is kept as authored: {Truncate(html[start..end])}"));

        var src = Get("src");
        if (string.IsNullOrWhiteSpace(src)) { Malformed("it has no src"); return null; }
        var dark = Get("data-bevel-dark");
        if (string.IsNullOrWhiteSpace(dark)) dark = null;
        var sizes = Get("data-bevel-sizes");
        if (string.IsNullOrWhiteSpace(sizes)) sizes = options.Sizes;
        var theme = options.Theme;
        if (Get("data-bevel-theme") is { } t)
        {
            if (t.Equals("media", StringComparison.OrdinalIgnoreCase)) theme = BevelImageTheme.Media;
            else if (t.Equals("attribute", StringComparison.OrdinalIgnoreCase)) theme = BevelImageTheme.Attribute;
            else { Malformed($"data-bevel-theme must be 'media' or 'attribute', not '{t}'"); return null; }
        }

        IReadOnlyList<int>? widths = null;
        var widthsRaw = Get("data-bevel-widths");
        if (Has("data-bevel-widths"))
        {
            var parsed = new List<int>();
            if ((widthsRaw ?? "").Length > ImageLimits.MaxWidthsAttributeLength)
            {
                Malformed($"data-bevel-widths is longer than {ImageLimits.MaxWidthsAttributeLength} characters");
                return null;
            }

            foreach (var part in (widthsRaw ?? "").Split(',', StringSplitOptions.TrimEntries))
            {
                if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var w) || w <= 0)
                {
                    Malformed($"data-bevel-widths must be a comma-separated list of positive integers, not '{widthsRaw}'");
                    return null;
                }

                parsed.Add(w);
            }

            parsed = [.. parsed.Distinct()];
            if (!ImageLimits.WidthsAreWithinLimits(parsed, out var limitWhy))
            {
                Malformed("data-bevel-widths " + limitWhy);
                return null;
            }

            widths = parsed;
        }

        var local = IsSiteLocal(src);
        if (dark is not null && !local)
        {
            Malformed("data-bevel-dark needs a site-local src");
            return null;
        }

        if (!local) return Stripped(html, start, end, attrs);

        var key = new ImageKey(src, dark, sizes, widthsRaw);
        if (!cache.TryGetValue(key, out var prepared))
        {
            try
            {
                prepared = await images.PrepareAsync(new BevelImageRequest(src)
                {
                    DarkSrc = dark,
                    Sizes = sizes,
                    Widths = widths,
                    OnUnresolved = BevelImageFailureMode.Warn,
                    Markdown = true, // content image: MarkdownSizes ?? Sizes is the sizes default, and a blank value means "not set"
                }, ct).ConfigureAwait(false);
            }
            catch (ImageDiagnosticException ex)
            {
                logger.LogWarning("{Message}", ex.Message.Replace("error ", "warning ", StringComparison.Ordinal));
                return Stripped(html, start, end, attrs);
            }

            cache[key] = prepared;
        }

        // Nothing to gain (unresolved, skipped, unreadable): keep the author's bytes, minus the marker attributes.
        if (!prepared.IsOptimized && prepared.Width is null && prepared.Dark is null) return Stripped(html, start, end, attrs);

        if (theme == BevelImageTheme.Media && ImageMarkupWriter.RatiosDiffer(prepared))
            logger.LogDebug("Marked image {Src} and its dark image {Dark} have different aspect ratios; the layout shifts when the color scheme changes.",
                prepared.Src, prepared.Dark!.Src);

        string? alt = null;
        var loading = "lazy";
        var extra = new List<KeyValuePair<string, object?>>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in attrs)
        {
            if (!seen.Add(a.Name) || a.Name.StartsWith("data-bevel-", StringComparison.OrdinalIgnoreCase) ||
                a.Name.Equals("src", StringComparison.OrdinalIgnoreCase)) continue; // the first of a duplicate wins, as in HTML
            if (a.Name.Equals("alt", StringComparison.OrdinalIgnoreCase)) alt = a.Value ?? "";
            else if (a.Name.Equals("loading", StringComparison.OrdinalIgnoreCase)) loading = a.Value ?? "lazy";
            else if (HtmlAttributeName.IsValid(a.Name)) extra.Add(new KeyValuePair<string, object?>(a.Name, a.Value is null ? true : a.Value));
        }

        return ImageMarkupWriter.Write(prepared, alt, extra, loading, themeMode: theme);
    }

    /// <summary>The original tag with every <c>data-bevel-*</c> attribute removed and all other bytes kept.</summary>
    private static string Stripped(string html, int start, int end, List<Attr> attrs)
    {
        var sb = new System.Text.StringBuilder();
        var at = start;
        foreach (var a in attrs)
        {
            if (!a.Name.StartsWith("data-bevel-", StringComparison.OrdinalIgnoreCase)) continue;
            sb.Append(html, at, a.Start - at);
            at = a.End;
        }

        return sb.Append(html, at, end - at).ToString();
    }

    /// <summary>A path-absolute URL (<c>/a.png</c>): not protocol-relative, not <c>data:</c>, not external.</summary>
    private static bool IsSiteLocal(string src) => src.StartsWith('/') && !src.StartsWith("//", StringComparison.Ordinal) &&
                                                    !src.StartsWith("/\\", StringComparison.Ordinal);

    private static string Truncate(string s) => s.Length <= 160 ? s : s[..160] + "…";
}
