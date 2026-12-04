using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.Pagefind.Internal;

/// <summary>Metadata written next to the retained dev index (<c>pagefind-dev.json</c>). Never contains absolute paths.</summary>
internal sealed record PagefindDevIndexInfo(DateTimeOffset BuiltAt, string? PagefindVersion, string Trust);

/// <summary>Paths and validation for the retained dev index (C1–C3).</summary>
internal static class PagefindDevIndexPaths
{
    public static StringComparison PathComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Full path of the dev index directory, or null when the setting is invalid (not relative, has <c>..</c>, escapes the content root).</summary>
    public static string? Resolve(string contentRoot, string? devIndexDirectory)
    {
        if (!IsValidRelative(devIndexDirectory)) return null;
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(contentRoot));
        var full = Path.GetFullPath(Path.Combine(root, devIndexDirectory!));
        return full.StartsWith(root + Path.DirectorySeparatorChar, PathComparison) ? Path.TrimEndingDirectorySeparator(full) : null;
    }

    public static bool IsValidRelative(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || Path.IsPathRooted(dir) || dir.Contains('\0')) return false;
        return !dir.Split('/', '\\').Any(static s => s == "..");
    }

    public static string MetadataPath(string devDirectory) => devDirectory + ".json";

    public static bool IsLink(FileSystemInfo i) => i.LinkTarget is not null || i.Attributes.HasFlag(FileAttributes.ReparsePoint);
}

/// <summary>
///     Copies the freshly built index to <c>&lt;ContentRoot&gt;/&lt;DevIndexDirectory&gt;</c> (temp sibling, then swap) and writes
///     sibling metadata. Failures are logged as warnings and never fail the export: the exported output is already good and the
///     dev copy is a convenience.
/// </summary>
internal sealed class PagefindDevIndex(
    IOptions<BevelPagefindOptions> options,
    IHostEnvironment environment,
    ILogger<PagefindDevIndex> logger,
    TimeProvider? time = null) : IPagefindIndexRetention
{
    public Task RetainAsync(PagefindIndexBuild build, CancellationToken cancellationToken)
    {
        var o = options.Value;
        try
        {
            var target = PagefindDevIndexPaths.Resolve(environment.ContentRootPath, o.DevIndexDirectory);
            if (target is null)
            {
                logger.LogWarning(Diagnostics.EventFor(Diagnostics.InvalidOptions), "{Message}",
                    Diagnostics.FormatAs("warning", Diagnostics.InvalidOptions, $"DevIndexDirectory '{o.DevIndexDirectory}' must be a relative path inside the content root; the dev index was not retained."));
                return Task.CompletedTask;
            }

            if (!Directory.Exists(build.BundleDirectory)) return Task.CompletedTask;
            Retain(build.BundleDirectory, target, new PagefindDevIndexInfo((time ?? TimeProvider.System).GetUtcNow(), build.Version, build.Trust.ToWire()), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(Diagnostics.StepEvent, ex, "Could not retain the Pagefind dev index ({Reason}); the export itself succeeded.", ex.Message);
        }

        return Task.CompletedTask;
    }

    private void Retain(string bundle, string target, PagefindDevIndexInfo info, CancellationToken ct)
    {
        var parent = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(parent);
        var name = Path.GetFileName(target);
        CleanupLeftovers(parent, name);
        var temp = Path.Combine(parent, $"{name}.tmp-{Guid.NewGuid():N}");
        try
        {
            CopyRegularFiles(new DirectoryInfo(bundle), temp, ct);
            Swap(temp, target);
        }
        finally
        {
            if (Directory.Exists(temp)) TryDelete(temp);
        }

        // Metadata is a sibling file, written via temp + replace, so the served directory only ever holds the bundle.
        var meta = PagefindDevIndexPaths.MetadataPath(target);
        var tempMeta = meta + $".tmp-{Guid.NewGuid():N}";
        File.WriteAllText(tempMeta, JsonSerializer.Serialize(new
        {
            builtAt = info.BuiltAt.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            pagefindVersion = info.PagefindVersion,
            trust = info.Trust,
        }));
        File.Move(tempMeta, meta, overwrite: true);
    }

    /// <summary>Copies regular files only; anything with a link target or reparse point is skipped with a warning and never followed.</summary>
    private void CopyRegularFiles(DirectoryInfo source, string destination, CancellationToken ct)
    {
        Directory.CreateDirectory(destination);
        foreach (var entry in source.EnumerateFileSystemInfos())
        {
            ct.ThrowIfCancellationRequested();
            if (PagefindDevIndexPaths.IsLink(entry))
            {
                logger.LogWarning(Diagnostics.StepEvent, "Skipping link '{Name}' while retaining the Pagefind dev index.", entry.Name);
                continue;
            }

            var dest = Path.Combine(destination, entry.Name);
            if (entry is DirectoryInfo d) CopyRegularFiles(d, dest, ct);
            else if (entry is FileInfo f) f.CopyTo(dest);
        }
    }

    /// <summary>Test seam for the directory move used by the swap.</summary>
    internal Action<string, string> MoveDirectory { get; set; } = Directory.Move;

    /// <summary>
    ///     Safe swap: current -> sibling <c>.old-guid</c>, temp -> target, then delete the backup. If the second move fails the
    ///     backup is moved back so the last working index survives. (Directory.Move cannot overwrite on Windows.)
    /// </summary>
    private void Swap(string temp, string target)
    {
        string? old = null;
        if (Directory.Exists(target))
        {
            old = $"{target}.old-{Guid.NewGuid():N}";
            MoveDirectory(target, old);
        }

        try
        {
            MoveDirectory(temp, target);
        }
        catch
        {
            if (old is not null)
            {
                try
                {
                    if (Directory.Exists(target)) TryDelete(target);
                    MoveDirectory(old, target);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning(Diagnostics.StepEvent, ex, "Could not restore the previous Pagefind dev index; backup left at '{Backup}'.", Path.GetFileName(old));
                }
            }

            throw;
        }

        if (old is not null && !TryDelete(old))
            logger.LogWarning(Diagnostics.StepEvent, "Could not delete the previous Pagefind dev index backup '{Backup}'; it will be cleaned up on the next run.", Path.GetFileName(old));
    }

    /// <summary>
    ///     Best-effort removal of <c>.old-*</c>/<c>.tmp-*</c> siblings left by crashed runs. They are never served (only the exact dir is).
    ///     <c>.old-*</c> backups are only deleted once a working index exists at the target: if recovery failed, they are kept so a
    ///     later run can retry, and the next successful retention cleans them up.
    /// </summary>
    private void CleanupLeftovers(string parent, string name)
    {
        try
        {
            RecoverInterruptedSwap(parent, name);
            var targetExists = Directory.Exists(Path.Combine(parent, name));
            foreach (var d in Directory.EnumerateDirectories(parent))
            {
                var n = Path.GetFileName(d);
                if (n.StartsWith(name + ".tmp-", StringComparison.Ordinal)) TryDelete(d);
                else if (targetExists && n.StartsWith(name + ".old-", StringComparison.Ordinal)) TryDelete(d);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    ///     If a run was interrupted between the swap's two moves, the target is missing and the last working index only exists as
    ///     <c>.old-*</c>. Move the most recent real (non-link, non-empty) backup back. <c>.tmp-*</c> is never promoted (may be partial).
    /// </summary>
    private void RecoverInterruptedSwap(string parent, string name)
    {
        var target = Path.Combine(parent, name);
        if (Directory.Exists(target) || File.Exists(target)) return;
        try
        {
            var candidate = Directory.EnumerateDirectories(parent, name + ".old-*")
                .Select(static p => new DirectoryInfo(p))
                .Where(static d => !PagefindDevIndexPaths.IsLink(d) && d.EnumerateFileSystemInfos().Any())
                .OrderByDescending(static d => d.LastWriteTimeUtc > d.CreationTimeUtc ? d.LastWriteTimeUtc : d.CreationTimeUtc)
                .FirstOrDefault();
            if (candidate is null) return;
            MoveDirectory(candidate.FullName, target);
            logger.LogWarning(Diagnostics.StepEvent, "Recovered the previous Pagefind dev index from interrupted backup '{Backup}'.", candidate.Name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(Diagnostics.StepEvent, ex, "Could not recover the previous Pagefind dev index from an interrupted backup ({Reason}).", ex.Message);
        }
    }

    private static bool TryDelete(string path)
    {
        try
        {
            // Never follow links: remove the link itself.
            var info = new DirectoryInfo(path);
            if (PagefindDevIndexPaths.IsLink(info)) { info.Delete(); return true; }
            Directory.Delete(path, recursive: true);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}
