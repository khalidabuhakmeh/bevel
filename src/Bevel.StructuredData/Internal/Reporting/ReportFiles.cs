using System.Net;
using System.Text;
using System.Text.Json;

namespace Bevel.StructuredData.Internal;

/// <summary>Resolves the report location (confined to the content root) and writes the JSON and Markdown files atomically.</summary>
internal static class ReportFiles
{
    public const string JsonName = "structured-data-report.json";
    public const string MarkdownName = "structured-data-report.md";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>Full report directory, or <c>null</c> when <paramref name="reportDirectory"/> is empty, unsafe or outside the content root.</summary>
    public static string? ResolveDirectory(string contentRoot, string? reportDirectory)
    {
        if (string.IsNullOrWhiteSpace(reportDirectory) || reportDirectory.Any(char.IsControl)) return null;
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(contentRoot));
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(root, reportDirectory)));
        var cmp = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return full.StartsWith(root + Path.DirectorySeparatorChar, cmp) ? full : null;
    }

    /// <summary>Path of the Markdown report relative to the content root, with forward slashes.</summary>
    public static string DisplayPath(string contentRoot, string dir) =>
        Path.GetRelativePath(contentRoot, Path.Combine(dir, MarkdownName)).Replace('\\', '/');

    public static bool IsUnder(string path, string directory)
    {
        var d = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)) + Path.DirectorySeparatorChar;
        var cmp = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return Path.GetFullPath(path).StartsWith(d, cmp);
    }

    /// <summary>
    ///     Writes the report only when every existing path component from the content root down to the directory is a real
    ///     directory (no symlink / reparse point) and the resolved directory is not under <paramref name="outputRoot"/>.
    ///     Returns <c>null</c> on success, otherwise a short sanitized reason (nothing is written).
    /// </summary>
    public static string? TryWrite(StructuredDataReportSnapshot snapshot, string directory, string contentRoot, string? outputRoot = null)
    {
        var reason = CheckPath(directory, contentRoot, outputRoot, create: false);
        if (reason is not null) return reason;
        Directory.CreateDirectory(directory);
        reason = CheckPath(directory, contentRoot, outputRoot, create: true);
        if (reason is not null) return reason;
        foreach (var name in new[] { JsonName, MarkdownName })
        {
            var dest = Path.Combine(directory, name);
            if (IsLink(new FileInfo(dest))) return "report file '" + DiagnosticText.Safe(name) + "' is a symbolic link";
        }

        Atomic(Path.Combine(directory, JsonName), JsonSerializer.Serialize(snapshot, JsonOptions));
        Atomic(Path.Combine(directory, MarkdownName), Markdown(snapshot));
        return null;
    }

    private static bool IsLink(FileSystemInfo i) =>
        i.Exists && (i.LinkTarget is not null || (i.Attributes & FileAttributes.ReparsePoint) != 0);

    private static string? CheckPath(string directory, string contentRoot, string? outputRoot, bool create)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(contentRoot));
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        var rel = Path.GetRelativePath(root, full);
        if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel)) return "report directory is outside the content root";
        var current = root;
        foreach (var part in rel.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            var info = new DirectoryInfo(current);
            if (!info.Exists) { if (File.Exists(current) || IsLink(new FileInfo(current))) return "a report path component is not a directory"; break; }
            if (IsLink(info)) return "a report path component is a symbolic link: " + DiagnosticText.Safe(Path.GetRelativePath(root, current));
        }

        // Canonical check on the nearest existing ancestor (the directory itself may not exist yet).
        var probe = full;
        while (!Directory.Exists(probe) && Path.GetDirectoryName(probe) is { } up) probe = up;
        var realRoot = Canonical(root);
        var realDir = Canonical(probe);
        var cmp = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!(realDir + Path.DirectorySeparatorChar).StartsWith(realRoot + Path.DirectorySeparatorChar, cmp)) return "report directory resolves outside the content root";
        if (outputRoot is not null)
        {
            var realOut = Canonical(outputRoot);
            if (IsUnder(full, outputRoot) || IsUnder(realDir + Path.DirectorySeparatorChar, realOut) || IsUnder(full, realOut)
                || string.Equals(realDir, realOut, cmp))
                return "report directory resolves inside the export output";
        }

        if (create && !Directory.Exists(full)) return "report directory could not be created";

        return null;
    }

    /// <summary>Real path with every symlink along it resolved.</summary>
    private static string Canonical(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var parts = full.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        var current = Path.GetPathRoot(full) ?? "";
        foreach (var part in parts)
        {
            current = Path.Combine(current, part);
            FileSystemInfo info = new DirectoryInfo(current);
            if (!info.Exists) continue;
            var target = info.ResolveLinkTarget(true);
            if (target is not null) current = Path.TrimEndingDirectorySeparator(target.FullName);
        }

        return current;
    }

    internal static string Markdown(StructuredDataReportSnapshot s)
    {
        var sb = new StringBuilder();
        sb.Append("# Structured data report\n\n");
        sb.Append("Generated ").Append(s.GeneratedAt.ToString("u")).Append(". Google guidance checked on ").Append(s.CheckedOn).Append(".\n\n");
        sb.Append("These are recommendations from Google's structured data guidance, not errors. Pages still render and export; ")
            .Append("adding the properties can make a page eligible for richer search results.\n\n");
        if (s.Pages.Count == 0) sb.Append("No findings.\n");
        foreach (var page in s.Pages)
        {
            sb.Append("## ").Append(Cell(page.Route)).Append("\n\n");
            sb.Append("| Code | Severity | Node type | Property | Node @id | Docs |\n|---|---|---|---|---|---|\n");
            foreach (var i in page.Issues)
                sb.Append("| ").Append(Cell(i.Code)).Append(" | ").Append(Cell(i.Severity)).Append(" | ").Append(Cell(i.NodeType))
                    .Append(" | ").Append(Cell(i.Property)).Append(" | ").Append(Cell(i.NodeId)).Append(" | ")
                    .Append(DocLink(i.DocUrl)).Append(" |\n");
            sb.Append('\n');
        }

        return sb.ToString();
    }

    // Untrusted text is HTML-encoded (so raw HTML in Markdown renderers cannot become elements) and Markdown control characters are escaped.
    private static string Cell(string? v)
    {
        if (v is null) return "";
        var sb = new StringBuilder();
        foreach (var c in WebUtility.HtmlEncode(v))
        {
            switch (c)
            {
                case '\\': case '|': case '`': case '[': case ']': case '(': case ')': case '*': case '_': case '~': case '!':
                    sb.Append('\\').Append(c); break;
                case '\r': case '\n': case '\u2028': case '\u2029': case '\u0085': sb.Append(' '); break;
                default: sb.Append(char.IsControl(c) ? ' ' : c); break;
            }
        }

        return sb.ToString();
    }

    /// <summary>A link is emitted only for the package's own documentation URLs (trusted constants); anything else is plain escaped text.</summary>
    private static string DocLink(string? url)
    {
        if (url is null) return "";
        var trusted = url.StartsWith("https://developers.google.com/", StringComparison.Ordinal)
                      || url.StartsWith("https://khalidabuhakmeh.github.io/bevel/", StringComparison.Ordinal)
                     ;
        if (trusted && url.All(static c => char.IsAsciiLetterOrDigit(c) || c is '/' or '.' or '-' or '_' or ':' or '#' or '?' or '=' or '%' or '~'))
            return "[docs](" + url + ")";
        return Cell(url);
    }

    private static void Atomic(string path, string content)
    {
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            File.Move(tmp, path, overwrite: true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
}
