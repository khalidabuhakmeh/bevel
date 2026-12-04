using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bevel;

/// <summary>The persisted summary of the last export (no absolute paths, no content).</summary>
internal sealed record LastExportSummary(
    int SchemaVersion,
    DateTimeOffset FinishedAt,
    int Written,
    int Unchanged,
    int Deleted,
    long TotalBytes,
    int RouteCount,
    int WarningsCount,
    string? GitShortHash,
    long? DurationMs,
    string? OutputDirectory);

/// <summary>
///     Export step that records <c>&lt;ContentRoot&gt;/obj/bevel/last-export.json</c> so the dev server can show the last
///     export. It runs on every export, never writes into the export output, refuses symbolic-link path components,
///     writes atomically (temp file + move) and never fails the export (errors are logged at debug level).
/// </summary>
internal sealed class LastExportSummaryStep(IHostEnvironment environment, ILogger<LastExportSummaryStep> logger)
    : IBevelExportStep
{
    internal const string RelativeDirectory = "obj/bevel";
    internal const string FileName = "last-export.json";

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private static StringComparison PathComparison => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    public Task RunAsync(BevelExportContext context, CancellationToken cancellationToken)
    {
        try
        {
            var contentRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(environment.ContentRootPath));
            var summary = Build(context, contentRoot);
            var reason = TryWrite(summary, contentRoot, context.OutputDirectory);
            if (reason is not null) logger.LogDebug("Bevel did not write last-export.json: {Reason}", reason);
        }
        catch (Exception ex)
        {
            logger.LogDebug("Bevel could not write last-export.json ({ExceptionType}).", ex.GetType().Name);
        }

        return Task.CompletedTask;
    }

    private static LastExportSummary Build(BevelExportContext context, string contentRoot)
    {
        var stats = context.Services.GetService<BevelStaticExporter>()?.LastExport;
        var files = context.Result.Files;
        var warnings = 0;
        foreach (var blob in context.Services.GetServices<BevelDataBuildStats>()
                     .DistinctBy(static b => b.Source, StringComparer.Ordinal))
            try
            {
                warnings += JsonSerializer.Deserialize<BevelStatsSnapshot>(blob.Json, BevelStatsSnapshot.Options)
                    ?.Warnings.Count ?? 0;
            }
            catch (JsonException)
            {
            }

        return new LastExportSummary(1, DateTimeOffset.UtcNow,
            stats?.Written ?? files.Count, stats?.Unchanged ?? 0, stats?.Deleted ?? 0,
            stats?.TotalBytes ?? files.Sum(static f => f.ByteCount), context.Routes.Count, warnings,
            context.Services.GetService<BevelBuildInfo>()?.Git.ShortHash,
            (long)context.Result.Elapsed.TotalMilliseconds, RelativeToRoot(contentRoot, context.OutputDirectory));
    }

    /// <summary>Path relative to the content root with forward slashes; <c>null</c> when it lies outside the root.</summary>
    internal static string? RelativeToRoot(string contentRoot, string path)
    {
        try
        {
            var rel = Path.GetRelativePath(contentRoot, Path.GetFullPath(path));
            if (rel == "." || Path.IsPathRooted(rel) || rel == ".." ||
                rel.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                rel.StartsWith("../", StringComparison.Ordinal))
                return null;
            return rel.Replace('\\', '/');
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    internal static bool IsLink(FileSystemInfo i)
    {
        return i.Exists && (i.LinkTarget is not null || (i.Attributes & FileAttributes.ReparsePoint) != 0);
    }

    /// <summary>Returns <c>null</c> on success, else a short reason; nothing is written when the location is unsafe.</summary>
    internal static string? TryWrite(LastExportSummary summary, string contentRoot, string outputRoot)
    {
        var dir = Path.Combine(contentRoot, "obj", "bevel");
        var reason = Check(dir, contentRoot, outputRoot);
        if (reason is not null) return reason;
        Directory.CreateDirectory(dir);
        reason = Check(dir, contentRoot, outputRoot);
        if (reason is not null) return reason;

        var dest = Path.Combine(dir, FileName);
        if (IsLink(new FileInfo(dest)) || Directory.Exists(dest)) return "target is a link or directory";
        var tmp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(summary, Json), new UTF8Encoding(false));
            File.Move(tmp, dest, true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }

        return null;
    }

    private static string? Check(string dir, string contentRoot, string outputRoot)
    {
        var current = contentRoot;
        foreach (var part in new[] { "obj", "bevel" })
        {
            current = Path.Combine(current, part);
            if (File.Exists(current)) return "a path component is a file";
            var info = new DirectoryInfo(current);
            if (!info.Exists) break;
            if (IsLink(info)) return "a path component is a symbolic link";
        }

        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)) + Path.DirectorySeparatorChar;
        var output = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputRoot)) + Path.DirectorySeparatorChar;
        if (full.StartsWith(output, PathComparison)) return "location is inside the export output";
        return null;
    }
}
