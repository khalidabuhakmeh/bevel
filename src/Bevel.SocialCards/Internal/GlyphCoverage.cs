using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Meziantou.Framework.Fonts;

namespace Bevel.SocialCards.Internal;

/// <summary>
///     BEVEL104: finds characters in a card's rendered text that no font available to the document covers. Works on the
///     final HTML: the text content of the body (never <c>&lt;style&gt;</c>/<c>&lt;script&gt;</c>) is split into text
///     elements (graphemes), the base code point of each is looked up in the cmap of every <c>@font-face</c> font in
///     the document (bundled Inter, <c>Fonts</c> and <c>@font-face</c> rules in user stylesheets, honoring
///     <c>unicode-range</c>). It is a coverage check only: no shaping (ligatures, GSUB/GPOS) is verified.
///     The engine's bundled fallback fonts (Arimo/Tinos/Cousine) render Latin, Greek and Cyrillic when a stack falls
///     back to them, so those ranges count as covered. Parsed <c>FontFace</c> objects are cached per content hash.
/// </summary>
internal sealed partial class GlyphCoverage
{
    private static readonly PooledFontEnvironment Environment = new(FontResourceLimits.Default, 64L << 20);

    // Code point ranges the engine's bundled fallback fonts cover (Latin, Latin Ext, Greek, Cyrillic, general punctuation, currency).
    private static readonly (int Lo, int Hi)[] FallbackRanges =
        [(0x20, 0x7E), (0xA0, 0x052F), (0x1E00, 0x1FFF), (0x2000, 0x206F), (0x20A0, 0x20CF), (0x2100, 0x214F)];

    private readonly ConcurrentDictionary<string, Lazy<FontFace[]>> _faces = new(StringComparer.Ordinal);

    /// <summary>Distinct uncovered base code points in first-seen order (empty when everything is covered).</summary>
    public async Task<IReadOnlyList<int>> FindMissingAsync(string html, ISocialCardAssetSource assets, CancellationToken cancellationToken)
    {
        var text = ExtractText(html);
        var wanted = BaseCodePoints(text);
        if (wanted.Count == 0) return [];

        var sources = new List<(FontFace[] Faces, (int Lo, int Hi)[]? Ranges)>();
        foreach (var rule in FontFaceRules(html))
        {
            var asset = await assets.TryGetAsync(rule.Url, cancellationToken).ConfigureAwait(false);
            if (asset is null) continue;
            var faces = _faces.GetOrAdd(asset.Sha256, _ => new Lazy<FontFace[]>(() => Load(asset.Bytes))).Value;
            if (faces.Length > 0) sources.Add((faces, rule.Ranges));
        }

        var missing = new List<int>();
        foreach (var cp in wanted)
        {
            if (IsFallbackCovered(cp) || sources.Exists(s => Covers(s, cp))) continue;
            missing.Add(cp);
        }

        return missing;
    }

    private static bool Covers((FontFace[] Faces, (int Lo, int Hi)[]? Ranges) s, int cp)
    {
        if (s.Ranges is { } r && !Array.Exists(r, x => cp >= x.Lo && cp <= x.Hi)) return false;
        foreach (var f in s.Faces)
        {
            if (f.MapCodePoint(cp) != 0) return true;
        }

        return false;
    }

    private static bool IsFallbackCovered(int cp) => Array.Exists(FallbackRanges, r => cp >= r.Lo && cp <= r.Hi);

    private static FontFace[] Load(byte[] bytes)
    {
        try
        {
            return FontLoader.Load(bytes, Environment, false);
        }
        catch (Exception)
        {
            return []; // unreadable font: treated as covering nothing (the engine reports its own problem)
        }
    }

    /// <summary>Text content of the body: tags, comments, style and script removed, entities decoded.</summary>
    internal static string ExtractText(string html)
    {
        var bodyStart = html.IndexOf("<body", StringComparison.OrdinalIgnoreCase);
        var body = bodyStart >= 0 ? html[bodyStart..] : html;
        body = BlockRegex().Replace(body, " ");
        body = TagRegex().Replace(body, " ");
        return WebUtility.HtmlDecode(body);
    }

    /// <summary>Base code point of every text element, skipping whitespace, controls and invisible joiner/selector/mark characters.</summary>
    internal static List<int> BaseCodePoints(string text)
    {
        var seen = new HashSet<int>();
        var result = new List<int>();
        var e = StringInfo.GetTextElementEnumerator(text);
        while (e.MoveNext())
        {
            foreach (var rune in ((string)e.Current).EnumerateRunes())
            {
                if (IsIgnorable(rune)) continue;
                if (seen.Add(rune.Value)) result.Add(rune.Value);
                break; // only the base of a cluster: later runes are marks, joiners, modifiers or sequence members
            }
        }

        return result;
    }

    private static bool IsIgnorable(Rune r)
    {
        var v = r.Value;
        if (v is >= 0xFE00 and <= 0xFE0F or >= 0xE0100 and <= 0xE01EF or >= 0x1F3FB and <= 0x1F3FF) return true; // variation selectors, skin tones
        if (v is 0x200B or 0x200C or 0x200D or 0x2060 or 0xFEFF or 0x00AD) return true;
        if (v is >= 0x200E and <= 0x200F or >= 0x202A and <= 0x202E or >= 0x2066 and <= 0x2069 or 0x061C) return true; // bidi
        if (Rune.IsWhiteSpace(r) || Rune.IsControl(r)) return true;
        var cat = Rune.GetUnicodeCategory(r);
        return cat is UnicodeCategory.Format or UnicodeCategory.NonSpacingMark or UnicodeCategory.OtherNotAssigned or UnicodeCategory.PrivateUse or UnicodeCategory.Surrogate;
    }

    private readonly record struct FaceRule(string Url, (int Lo, int Hi)[]? Ranges);

    private static IEnumerable<FaceRule> FontFaceRules(string html)
    {
        foreach (Match style in StyleRegex().Matches(html))
        {
            foreach (Match rule in FontFaceRegex().Matches(style.Groups[1].Value))
            {
                var block = rule.Groups[1].Value;
                var url = SrcUrlRegex().Match(block);
                if (!url.Success) continue;
                var range = UnicodeRangeRegex().Match(block);
                yield return new FaceRule(WebUtility.HtmlDecode(url.Groups[1].Value.Trim()), range.Success ? ParseRanges(range.Groups[1].Value) : null);
            }
        }
    }

    private static (int Lo, int Hi)[] ParseRanges(string value)
    {
        var list = new List<(int, int)>();
        foreach (var part in value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var p = part.Replace("U+", "", StringComparison.OrdinalIgnoreCase).Replace("u+", "", StringComparison.Ordinal);
            try
            {
                if (p.Contains('?'))
                {
                    list.Add((Convert.ToInt32(p.Replace('?', '0'), 16), Convert.ToInt32(p.Replace('?', 'F'), 16)));
                }
                else if (p.Split('-') is [var lo, var hi])
                {
                    list.Add((Convert.ToInt32(lo, 16), Convert.ToInt32(hi, 16)));
                }
                else
                {
                    var c = Convert.ToInt32(p, 16);
                    list.Add((c, c));
                }
            }
            catch (FormatException)
            {
                // ignore a malformed descriptor
            }
        }

        return [.. list];
    }

    [GeneratedRegex(@"<(style|script)\b[^>]*>.*?</\1\s*>|<!--.*?-->", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BlockRegex();

    [GeneratedRegex(@"<[^>]*>", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"<style\b[^>]*>(.*?)</style\s*>", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StyleRegex();

    [GeneratedRegex(@"@font-face\s*\{([^}]*)\}", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FontFaceRegex();

    [GeneratedRegex(@"src\s*:[^;}]*?url\(\s*[""']?([^""')]+)[""']?\s*\)", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SrcUrlRegex();

    [GeneratedRegex(@"unicode-range\s*:\s*([^;}]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnicodeRangeRegex();
}
