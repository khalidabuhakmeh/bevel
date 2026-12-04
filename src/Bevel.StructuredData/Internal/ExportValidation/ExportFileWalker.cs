using Microsoft.Extensions.Logging;

namespace Bevel.StructuredData.Internal;

/// <summary>
///     V1: walks the canonical output root by manual recursion, never following symlinks or reparse points, yielding
///     only regular <c>*.html</c>/<c>*.htm</c> files whose full path stays under the root.
/// </summary>
internal sealed class ExportFileWalker(ILogger logger)
{
    private static readonly EnumerationOptions Options = new() { RecurseSubdirectories = false, AttributesToSkip = 0, IgnoreInaccessible = true };

    public IEnumerable<FileInfo> Enumerate(string outputDirectory)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputDirectory));
        var prefix = root + Path.DirectorySeparatorChar;
        var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var stack = new Stack<DirectoryInfo>();
        stack.Push(new DirectoryInfo(root));
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            List<FileSystemInfo> entries;
            try { entries = dir.EnumerateFileSystemInfos("*", Options).ToList(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            entries.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            foreach (var entry in entries)
            {
                if (!entry.FullName.StartsWith(prefix, cmp))
                {
                    logger.LogDebug("Skipping '{Path}': outside the export root.", DiagnosticText.Safe(entry.FullName));
                    continue;
                }

                if (entry.LinkTarget is not null || entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    logger.LogDebug("Skipping '{Path}': symbolic link or reparse point.", DiagnosticText.Safe(Path.GetRelativePath(root, entry.FullName)));
                    continue;
                }

                if (entry is DirectoryInfo d) stack.Push(d);
                else if (entry is FileInfo f && (f.Extension.Equals(".html", StringComparison.OrdinalIgnoreCase) || f.Extension.Equals(".htm", StringComparison.OrdinalIgnoreCase)))
                    yield return f;
            }
        }
    }
}
