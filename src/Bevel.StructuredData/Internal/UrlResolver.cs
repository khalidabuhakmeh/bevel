namespace Bevel.StructuredData.Internal;

/// <summary>Validates and absolutizes node URLs with the same rules as the options validator.</summary>
internal static class UrlResolver
{
    /// <summary>
    ///     Site-relative paths (single leading <c>/</c>) become absolute through <c>Links.AbsoluteUrl(Links.Asset(path))</c>;
    ///     absolute http(s) URLs pass through. Anything else is BEVEL119 (throws in export, logged and <c>null</c> live).
    /// </summary>
    public static string? Resolve(NodeWriteContext ctx, string? url, string property)
    {
        if (url is null) return null;
        if (!BevelStructuredDataOptionsValidator.IsSafeUrl(url))
        {
            ctx.Error(Diagnostics.InvalidUrl,
                $"{DiagnosticText.Safe(property)} '{DiagnosticText.Safe(url)}' must be an absolute http(s) URL or a site-relative path starting with a single '/'.");
            return null;
        }

        if (url[0] != '/') return url;
        try
        {
            return ctx.Links.AbsoluteUrl(ctx.Links.Asset(url));
        }
        catch (InvalidOperationException)
        {
            ctx.Error(Diagnostics.SiteUrlMissing, "BevelOptions.SiteUrl is required to build absolute URLs.");
            return null;
        }
    }
}
