
namespace Strop;

/// <summary>
/// Maps normalized route paths to relative output file paths on disk.
/// </summary>
internal static class StropOutputPathResolver
{
    /// <summary>True when the last route segment has a file extension (written verbatim, e.g. <c>/rss.xml</c>).</summary>
    internal static bool HasFileExtension(string lastDecodedSegment) => Path.HasExtension(lastDecodedSegment);

    /// <summary>
    /// The URL under which the exported file for <paramref name="route"/> is served for the given style:
    /// DirectoryIndex keeps the clean route (<c>/about</c> → <c>about/index.html</c>); FlatHtml appends <c>.html</c>
    /// to extensionless routes (<c>/about</c> → <c>/about.html</c>); root and routes with extensions are unchanged.
    /// Derived from the same rules as <see cref="ResolveRelativeFilePath"/> so links and files cannot diverge.
    /// </summary>
    public static string ResolveLinkUrl(string route, StropOutputStyle outputStyle)
    {
        var normalized = StropRouteTemplate.NormalizeRoute(route);
        if (normalized == "/" || outputStyle == StropOutputStyle.DirectoryIndex)
        {
            return normalized;
        }

        var file = ResolveRelativeFilePath(normalized, outputStyle);
        var last = normalized[(normalized.LastIndexOf('/') + 1)..];
        // Flat style: extensionless routes map to "<route>.html"
        return file.EndsWith(".html", StringComparison.OrdinalIgnoreCase) && !HasFileExtension(Uri.UnescapeDataString(last))
            ? normalized + ".html"
            : normalized;
    }

    public static string ResolveRelativeFilePath(string route, StropOutputStyle outputStyle)
    {
        var normalized = StropRouteTemplate.NormalizeRoute(route);
        if (normalized == "/")
        {
            return "index.html";
        }

        var decodedSegments = DecodeAndValidate(normalized, route);
        var last = decodedSegments[^1];
        if (HasFileExtension(last))
        {
            return string.Join('/', decodedSegments);
        }

        return outputStyle switch
        {
            StropOutputStyle.DirectoryIndex => string.Join('/', [.. decodedSegments, "index.html"]),
            StropOutputStyle.FlatHtml => string.Join('/', [.. decodedSegments[..^1], $"{last}.html"]),
            _ => throw new ArgumentOutOfRangeException(nameof(outputStyle), outputStyle, null)
        };
    }

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    /// <summary>
    /// Splits the route on '/', URL-decodes each segment until stable (so double-encoding cannot hide <c>..</c>) and rejects
    /// segments that could escape the output directory or are not portable file names.
    /// </summary>
    private static string[] DecodeAndValidate(string normalizedRoute, string originalRoute)
    {
        var raw = normalizedRoute.TrimStart('/').Split('/');
        var result = new string[raw.Length];
        for (var i = 0; i < raw.Length; i++)
        {
            var seg = raw[i];
            for (var pass = 0; pass < 5; pass++)
            {
                var next = Uri.UnescapeDataString(seg);
                if (next == seg) break;
                seg = next;
            }

            string? problem = null;
            if (string.IsNullOrWhiteSpace(seg)) problem = "is empty";
            else if (seg is "." or "..") problem = "is a relative path segment";
            else if (seg.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|', '\0']) >= 0 || seg.Any(char.IsControl))
                problem = "contains a path separator or a character that is not valid in file names";
            else if (seg.EndsWith('.') || seg.EndsWith(' ') || seg.StartsWith(' '))
                problem = "starts with a space or ends with a dot or space";
            else if (Reserved.Contains(seg.Contains('.') ? seg[..seg.IndexOf('.')] : seg))
                problem = "is a reserved device name";

            if (problem is not null)
            {
                throw new InvalidOperationException(
                    $"Route '{originalRoute}' cannot be exported: segment '{raw[i]}' (decoded '{seg}') {problem}. " +
                    "Fix the data that produces this URL (for example, sanitize slugs).");
            }
            result[i] = seg;
        }
        return result;
    }
}
