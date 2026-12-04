using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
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

    private static readonly ConcurrentDictionary<string, byte> Live =
        new(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal);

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
            // Register before the marker exists so a concurrent cleanup in this process can never see it unprotected.
            Live[System.IO.Path.GetFullPath(path)] = 0;
            var marker = new FileStream(System.IO.Path.Combine(path, MarkerFileName), FileMode.CreateNew,
                FileAccess.ReadWrite, FileShare.Read, 1, FileOptions.DeleteOnClose);
            var bytes = Encoding.UTF8.GetBytes(MarkerContent(Environment.ProcessId, CurrentStartTicks(),
                Guid.NewGuid().ToString("N")));
            marker.Write(bytes);
            marker.Flush();
            return new BevelExportStaging(path, marker);
        }
        catch
        {
            Live.TryRemove(System.IO.Path.GetFullPath(path), out _);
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
        while (avoid.Any(a => BevelOutputSafety.IsSameOrUnder(a, candidate) ||
                              BevelOutputSafety.IsSameOrUnder(BevelOutputSafety.ResolvePhysical(a),
                                  BevelOutputSafety.ResolvePhysical(candidate))) &&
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
        Live.TryRemove(System.IO.Path.GetFullPath(Path), out _);
    }

    internal static string MarkerContent(int pid, long startTicks, string instance)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{pid}\n{startTicks}\n{instance}\n");
    }

    private static long CurrentStartTicks()
    {
        try
        {
            using var me = Process.GetCurrentProcess();
            return me.StartTime.ToUniversalTime().Ticks;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>True: owner is gone. False: owner alive. Null: cannot tell.</summary>
    private static bool? OwnerIsDead(string markerPath)
    {
        string[] lines;
        try
        {
            using var fs = new FileStream(markerPath, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(fs, Encoding.UTF8);
            lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        if (lines.Length < 3 || !int.TryParse(lines[0], NumberStyles.None, CultureInfo.InvariantCulture, out var pid) ||
            !long.TryParse(lines[1], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)) return null;
        try
        {
            using var p = Process.GetProcessById(pid);
            if (p.HasExited) return true;
            if (ticks == 0) return false;
            var started = p.StartTime.ToUniversalTime().Ticks;
            // Different start time => the PID was reused by an unrelated process.
            return Math.Abs(started - ticks) > TimeSpan.FromSeconds(2).Ticks;
        }
        catch (ArgumentException)
        {
            return true; // no such process
        }
        catch
        {
            return null;
        }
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
                if (Live.ContainsKey(System.IO.Path.GetFullPath(dir))) continue;
                if (OwnerIsDead(marker) is not true)
                {
                    logger?.LogDebug("Leaving export staging directory '{Dir}': owner alive or unknown.", dir);
                    continue;
                }

                try
                {
                    // Re-check right before deleting.
                    if (Live.ContainsKey(System.IO.Path.GetFullPath(dir))) continue;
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
