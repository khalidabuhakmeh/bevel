using Microsoft.Extensions.Logging;

namespace Bevel;

/// <summary>
///     A scratch directory an export renders into before anything touches the output directory. It sits next to the
///     output directory (same volume, so committing is a rename) but never inside it or inside a directory that is
///     served or copied as assets. A marker file, held open exclusively for the export's lifetime, identifies it as
///     Bevel's and tells a crashed run's leftovers apart from a live export.
/// </summary>
internal sealed class BevelExportStaging : IDisposable
{
    public const string DirectoryPrefix = ".bevel-staging-";
    public const string MarkerFileName = ".bevel-staging";

    private readonly FileStream _marker;
    private int _counter;

    private BevelExportStaging(string path, FileStream marker)
    {
        Path = path;
        _marker = marker;
    }

    public string Path { get; }

    /// <summary>
    ///     Creates the staging directory. <paramref name="avoid" /> lists directories that are served or scanned as
    ///     assets; staging is never placed in or under them.
    /// </summary>
    public static BevelExportStaging Create(string targetRoot, IEnumerable<string?> avoid, ILogger? logger = null)
    {
        var avoidList = avoid.Where(static a => a is not null).Select(static a => a!).ToList();
        var parent = ChooseParent(targetRoot, avoidList);
        CleanLeftovers(parent, logger);

        var path = System.IO.Path.Combine(parent, DirectoryPrefix + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(path);
        try
        {
            var marker = new FileStream(System.IO.Path.Combine(path, MarkerFileName), FileMode.CreateNew,
                FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            return new BevelExportStaging(path, marker);
        }
        catch
        {
            TryDelete(path);
            throw;
        }
    }

    internal static string ChooseParent(string targetRoot, IReadOnlyList<string> avoid)
    {
        // Next to the output directory; when that does not exist yet, at its nearest existing ancestor (so a failed
        // export creates nothing).
        var candidate = System.IO.Path.GetDirectoryName(targetRoot.TrimEnd(System.IO.Path.DirectorySeparatorChar,
                            System.IO.Path.AltDirectorySeparatorChar)) ?? targetRoot;
        while (!Directory.Exists(candidate) && System.IO.Path.GetDirectoryName(candidate) is { } up) candidate = up;
        // Never somewhere that is served (web root) or copied as assets: walk up out of those.
        while (avoid.Any(a => BevelOutputSafety.IsSameOrUnder(a, candidate)) &&
               System.IO.Path.GetDirectoryName(candidate) is { } up) candidate = up;
        return candidate;
    }

    /// <summary>A fresh file path inside the staging directory.</summary>
    public string NextFilePath()
    {
        return System.IO.Path.Combine(Path, (++_counter).ToString("x") + ".tmp");
    }

    public void Dispose()
    {
        try
        {
            _marker.Dispose();
        }
        catch
        {
            // best effort
        }

        TryDelete(Path);
    }

    /// <summary>Deletes staging directories of crashed exports: ours (marker file present) and not held by a live export.</summary>
    private static void CleanLeftovers(string parent, ILogger? logger)
    {
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(parent, DirectoryPrefix + "*"))
            {
                var marker = System.IO.Path.Combine(dir, MarkerFileName);
                if (!File.Exists(marker) || BevelOutputSafety.IsLink(dir)) continue;
                try
                {
                    // Held exclusively by a running export => IOException => skipped.
                    using var probe = new FileStream(marker, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1,
                        FileOptions.DeleteOnClose);
                    probe.Dispose();
                    Directory.Delete(dir, true);
                    logger?.LogDebug("Removed leftover export staging directory '{Dir}'.", dir);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
