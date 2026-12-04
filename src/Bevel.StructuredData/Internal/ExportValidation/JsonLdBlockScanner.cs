using System.Net;
using System.Text.Json;

namespace Bevel.StructuredData.Internal;

/// <summary>
///     V2/V3: bounded, IndexOf-based scan for <c>application/ld+json</c> script blocks. Linear time; no regex. Every limit
///     and every malformed construct fails closed with BEVEL123 and stops scanning that file.
/// </summary>
internal static class JsonLdBlockScanner
{
    public const int MaxTagLength = 4 * 1024;
    public const int MaxAttributes = 32;
    public const int MaxBlockLength = 1024 * 1024;
    public const int MaxBlocks = 64;
    public const int MaxDepth = 64;
    public const string MarkerAttribute = "data-bevel-structured-data";
    public const long MaxFileBytes = 16L * 1024 * 1024;

    private const string Open = "<script";
    private const string Close = "</script";
    private const string LdJson = "application/ld+json";

    /// <summary>Scans <paramref name="html"/>; calls <paramref name="onBlock"/> for each valid block (the document is disposed afterwards).</summary>
    public static void Scan(string html, List<StructuredDataIssue> issues, Action<int, JsonElement, bool> onBlock)
    {
        var pos = 0;
        var blocks = 0;
        while (pos < html.Length)
        {
            var i = html.IndexOf(Open, pos, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return;
            var p = i + Open.Length;
            if (p >= html.Length) { Fail(issues, blocks, "script tag too large or malformed to validate (unterminated)."); return; }
            var c = html[p];
            if (!(char.IsWhiteSpace(c) || c is '>' or '/')) { pos = p; continue; }

            if (!ParseTag(html, p, out var tagEnd, out var type, out var marked, out var err))
            {
                Fail(issues, blocks, err!);
                return;
            }

            var bodyStart = tagEnd + 1;
            var selected = false;
            if (type is not null)
            {
                var decoded = DecodeType(type);
                if (decoded.Contains('&'))
                {
                    Fail(issues, blocks, "script type attribute could not be decoded unambiguously.");
                    return;
                }

                selected = decoded == LdJson || decoded.StartsWith(LdJson + ";", StringComparison.Ordinal);
            }

            var end = html.IndexOf(Close, bodyStart, StringComparison.OrdinalIgnoreCase);
            if (!selected)
            {
                pos = end < 0 ? bodyStart : end + Close.Length;
                continue;
            }

            var index = blocks++;
            if (blocks > MaxBlocks) { Fail(issues, index, $"more than {MaxBlocks} JSON-LD blocks in one file."); return; }
            if (end < 0) { Fail(issues, index, "unterminated JSON-LD script block."); return; }
            var len = end - bodyStart;
            if (len > MaxBlockLength) { Fail(issues, index, "JSON-LD block larger than 1 MB."); pos = end + Close.Length; continue; }

            var body = html.AsMemory(bodyStart, len);
            pos = end + Close.Length;
            if (body.Span.Contains('<')) { Fail(issues, index, "JSON-LD block contains a raw '<'."); continue; }
            try
            {
                using var doc = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = MaxDepth });
                onBlock(index, doc.RootElement, marked);
            }
            catch (JsonException)
            {
                Fail(issues, index, "JSON-LD block is not valid JSON.");
            }
        }
    }

    private static void Fail(List<StructuredDataIssue> issues, int block, string message) =>
        issues.Add(new StructuredDataIssue(Diagnostics.InvalidJsonLd, IssueSeverity.Error, message) { Block = block });

    private static string DecodeType(string rawType)
    {
        // WebUtility.HtmlDecode only knows the HTML 3.2 named set; browsers also decode these, so handle them explicitly.
        var pre = rawType.Contains('&')
            ? rawType.Replace("&plus;", "+", StringComparison.Ordinal).Replace("&sol;", "/", StringComparison.Ordinal)
                .Replace("&Tab;", "\t", StringComparison.Ordinal).Replace("&NewLine;", "\n", StringComparison.Ordinal)
            : rawType;
        return WebUtility.HtmlDecode(pre).Trim().ToLowerInvariant();
    }

    /// <summary>Parses attributes from <paramref name="p"/> to the closing '>' within the tag limits.</summary>
    private static bool ParseTag(string s, int p, out int tagEnd, out string? type, out bool marked, out string? error)
    {
        tagEnd = -1; type = null; marked = false;
        var limit = Math.Min(s.Length, p + MaxTagLength);
        const string TooBig = "script tag too large or malformed to validate.";
        var attrs = 0;
        var j = p;
        while (true)
        {
            while (j < limit && (char.IsWhiteSpace(s[j]) || s[j] == '/')) j++;
            if (j >= limit) { error = TooBig; return false; }
            if (s[j] == '>') { tagEnd = j; error = null; return true; }
            var ns = j;
            while (j < limit && !char.IsWhiteSpace(s[j]) && s[j] is not ('=' or '>' or '/')) j++;
            if (j == ns) j++; // stray '=' at name start
            var name = s.AsSpan(ns, j - ns);
            if (++attrs > MaxAttributes) { error = TooBig; return false; }
            while (j < limit && char.IsWhiteSpace(s[j])) j++;
            string? value = null;
            if (j < limit && s[j] == '=')
            {
                j++;
                while (j < limit && char.IsWhiteSpace(s[j])) j++;
                if (j >= limit) { error = TooBig; return false; }
                if (s[j] is '"' or '\'')
                {
                    var q = s[j];
                    var vs = ++j;
                    while (j < limit && s[j] != q) j++;
                    if (j >= limit) { error = TooBig; return false; }
                    value = s.Substring(vs, j - vs);
                    j++;
                }
                else
                {
                    var vs = j;
                    while (j < limit && !char.IsWhiteSpace(s[j]) && s[j] != '>') j++;
                    value = s.Substring(vs, j - vs);
                }
            }

            if (name.Equals(MarkerAttribute, StringComparison.OrdinalIgnoreCase)) marked = true;
            if (type is null && value is not null && name.Equals("type", StringComparison.OrdinalIgnoreCase)) type = value;
        }
    }
}
