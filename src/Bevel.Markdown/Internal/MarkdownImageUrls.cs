namespace Bevel.Markdown.Internal;

/// <summary>Decides which Markdown image URLs may be offered to the responsive-image service.</summary>
internal static class MarkdownImageUrls
{
    /// <summary>
    ///     True for relative URLs and single-slash site-rooted URLs. False for anything with a scheme, protocol-relative
    ///     forms (including backslash variants), <c>#</c> or <c>?</c> prefixes, empty URLs, and leading whitespace or controls.
    /// </summary>
    public static bool IsCandidate(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return false;
        }

        if (AssetBaseRewriter.IsRelative(url))
        {
            return true;
        }

        // Site-rooted: IsRelative rejects it, so apply the same stripping and allow exactly one leading '/'.
        if (url[0] <= ' ' || url[0] == '\x7f')
        {
            return false;
        }

        var u = url.Replace("\t", "").Replace("\r", "").Replace("\n", "");
        return u.Length > 1 && u[0] == '/' && u[1] is not ('/' or '\\');
    }
}
