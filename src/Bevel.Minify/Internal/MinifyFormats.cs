namespace Bevel.Minify.Internal;

/// <summary>Maps file extensions and content types to <see cref="BevelMinifyFormat" />.</summary>
internal static class MinifyFormats
{
    /// <summary>Detects the format from a path's extension (case-insensitive).</summary>
    public static bool TryDetect(string path, out BevelMinifyFormat format, out string contentType)
    {
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".css": format = BevelMinifyFormat.Css; break;
            case ".js" or ".mjs": format = BevelMinifyFormat.JavaScript; break;
            case ".html" or ".htm": format = BevelMinifyFormat.Html; break;
            default:
                format = default;
                contentType = string.Empty;
                return false;
        }

        contentType = GetContentType(format);
        return true;
    }

    /// <summary>Detects the format from a content type; parameters such as <c>charset</c> are ignored.</summary>
    public static bool TryFromContentType(string contentType, out BevelMinifyFormat format)
    {
        var semi = contentType.IndexOf(';');
        var mediaType = (semi >= 0 ? contentType[..semi] : contentType).Trim();
        if (mediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase)) format = BevelMinifyFormat.Html;
        else if (mediaType.Equals("text/css", StringComparison.OrdinalIgnoreCase)) format = BevelMinifyFormat.Css;
        else if (mediaType.Equals("text/javascript", StringComparison.OrdinalIgnoreCase) ||
                 mediaType.Equals("application/javascript", StringComparison.OrdinalIgnoreCase) ||
                 mediaType.Equals("application/x-javascript", StringComparison.OrdinalIgnoreCase))
            format = BevelMinifyFormat.JavaScript;
        else
        {
            format = default;
            return false;
        }

        return true;
    }

    /// <summary>The response content type for a format.</summary>
    public static string GetContentType(BevelMinifyFormat format) => format switch
    {
        BevelMinifyFormat.Css => "text/css; charset=utf-8",
        BevelMinifyFormat.JavaScript => "text/javascript; charset=utf-8",
        _ => "text/html; charset=utf-8"
    };
}
