using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.Markdown.Internal;

/// <summary>Prefixes relative link and image URLs on the AST (never on HTML). Mutates the document.</summary>
internal static class AssetBaseRewriter
{
    public static void Rewrite(MarkdownDocument document, string? assetBase)
    {
        if (string.IsNullOrEmpty(assetBase))
        {
            return;
        }

        var prefix = assetBase.TrimEnd('/');
        foreach (var link in document.Descendants<LinkInline>())
        {
            if (link.Url is { } url && IsRelative(url))
            {
                var joined = prefix + "/" + url;
                // A joined URL must not become protocol-relative ("//host" or "/\host") unless the base itself is.
                if ((joined.StartsWith("//", StringComparison.Ordinal) || joined.StartsWith("/\\", StringComparison.Ordinal))
                    && !(prefix.StartsWith("//", StringComparison.Ordinal) || prefix.StartsWith("/\\", StringComparison.Ordinal)))
                {
                    continue;
                }

                link.Url = joined;
            }
        }
    }

    internal static bool IsRelative(string url)
    {
        // Leading whitespace or control characters: browsers trim them, so we cannot reason about the URL. Leave it alone.
        if (url.Length == 0 || url[0] <= ' ' || url[0] == '\x7f')
        {
            return false;
        }

        // Browsers drop ASCII tab, CR and LF anywhere in a URL, so inspect the stripped form.
        var u = url.Replace("\t", "").Replace("\r", "").Replace("\n", "");
        if (u.Length == 0 || u[0] is '/' or '#' or '?' or '\\')
        {
            return false;
        }

        // A backslash before the first slash can turn into "//" after the browser normalizes it.
        var slash = u.IndexOf('/');
        if ((slash < 0 ? u : u[..slash]).Contains('\\'))
        {
            return false;
        }

        // Scheme: letter followed by letters/digits/+/-/. then ':' (https:, mailto:, data:).
        if (char.IsAsciiLetter(u[0]))
        {
            for (var i = 1; i < u.Length; i++)
            {
                var c = u[i];
                if (c == ':')
                {
                    return false;
                }

                if (!(char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.'))
                {
                    break;
                }
            }
        }

        return true;
    }
}
