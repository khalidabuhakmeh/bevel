using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.Markdown.Internal;

/// <summary>
///     Used when <c>AllowRawHtml</c> is <c>false</c>. Replaces link, image and autolink URLs that use
///     <c>javascript:</c>, <c>vbscript:</c> or <c>data:</c> with <c>#</c>. <c>data:image/*</c> is kept for images only,
///     except SVG. Not an HTML sanitizer.
/// </summary>
internal static class UnsafeUrlGuard
{
    public const string Replacement = "#";

    public static void Neutralize(MarkdownDocument document)
    {
        foreach (var link in document.Descendants<LinkInline>())
        {
            if (link.Url is { } url && IsUnsafe(url, link.IsImage))
            {
                link.Url = Replacement;
            }
        }

        foreach (var auto in document.Descendants<AutolinkInline>())
        {
            if (IsUnsafe(auto.Url, false))
            {
                auto.Url = Replacement;
            }
        }
    }

    internal static bool IsUnsafe(string? url, bool isImage)
    {
        if (string.IsNullOrEmpty(url))
        {
            return false;
        }

        // Browsers drop ASCII tab/CR/LF anywhere in a URL and trim leading C0 controls and spaces.
        var normalized = url.Replace("\t", "").Replace("\r", "").Replace("\n", "").TrimStart(Trim);
        var colon = normalized.IndexOf(':');
        if (colon <= 0)
        {
            return false;
        }

        var scheme = normalized[..colon].Trim(Trim).ToLowerInvariant();
        switch (scheme)
        {
            case "javascript":
            case "vbscript":
                return true;
            case "data":
                var rest = normalized[(colon + 1)..].TrimStart().ToLowerInvariant();
                return !(isImage && rest.StartsWith("image/", StringComparison.Ordinal)
                    && !rest.StartsWith("image/svg", StringComparison.Ordinal));
            default:
                return false;
        }
    }

    private static readonly char[] Trim = Enumerable.Range(0, 0x21).Append(0x7f).Select(static i => (char)i).ToArray();
}
