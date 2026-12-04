using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.Pagefind.Internal;

/// <summary>
///     Runs Pagefind over the exported site. The export root is the PathBase root, so Pagefind result URLs are relative to
///     <see cref="BevelExportContext.OutputDirectory"/>; the search UI must set <c>base-url</c> to
///     <see cref="BevelExportContext.PathBase"/>. The exporter's stale-file cleanup only removes manifest-owned files, so the
///     index folder survives between exports (and Pagefind rewrites it each run).
/// </summary>
internal sealed class PagefindExportStep(
    IOptions<BevelPagefindOptions> options,
    IPagefindBinaryResolver resolver,
    IPagefindProcessRunner runner,
    IPagefindIndexRetention retention,
    ILogger<PagefindExportStep> logger) : IBevelExportStep
{
    public async Task RunAsync(BevelExportContext context, CancellationToken cancellationToken)
    {
        var o = options.Value;
        if (!o.Enabled)
        {
            logger.LogInformation(Diagnostics.StepEvent, "Bevel.Pagefind is disabled; skipping indexing.");
            return;
        }

        // B2: the bundle directory must stay inside the output directory.
        var root = Path.GetFullPath(context.OutputDirectory);
        var bundle = Path.GetFullPath(Path.Combine(root, o.OutputSubdirectory));
        var rootWithSep = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        if (!bundle.StartsWith(rootWithSep, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new BevelPagefindException(Diagnostics.InvalidOptions,
                $"OutputSubdirectory '{o.OutputSubdirectory}' resolves outside the export directory.");

        EnsureNoLinks(bundle);

        // The lease spans the process lifetime (Windows keeps a FileShare.Read handle on the binary until it exits).
        await using var binary = await resolver.ResolveAsync(cancellationToken).ConfigureAwait(false);
        var args = PagefindArguments.Build(o, root);
        logger.LogInformation(Diagnostics.StepEvent, "Running Pagefind over '{Output}'.", root);

        var result = await runner.RunAsync(binary.Path, args, o.Timeout, cancellationToken).ConfigureAwait(false);
        if (result.TimedOut)
            throw new BevelPagefindException(Diagnostics.PagefindFailed,
                $"Pagefind did not finish within {o.Timeout} and was stopped. Increase BevelPagefindOptions.Timeout if the site is large.");
        if (result.ExitCode != 0)
        {
            var tail = result.StderrTail.Count == 0 ? "(no stderr output)" : string.Join(Environment.NewLine, result.StderrTail);
            throw new BevelPagefindException(Diagnostics.PagefindFailed,
                $"Pagefind exited with code {result.ExitCode}. Last stderr lines:{Environment.NewLine}{tail}{Environment.NewLine}");
        }

        await retention.RetainAsync(new PagefindIndexBuild(root, bundle, binary.Version, binary.Trust), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>B2 extended: the bundle directory and everything inside it must be free of symlinks/reparse points.</summary>
    internal static void EnsureNoLinks(string bundle)
    {
        var top = new DirectoryInfo(bundle);
        if (!top.Exists && !File.Exists(bundle) && top.LinkTarget is null) return;
        if (IsLink(top) || File.Exists(bundle)) throw LinkError(bundle);

        var pending = new Stack<DirectoryInfo>();
        pending.Push(top);
        while (pending.Count > 0)
        {
            foreach (var entry in pending.Pop().EnumerateFileSystemInfos())
            {
                if (IsLink(entry)) throw LinkError(entry.FullName);
                if (entry is DirectoryInfo d) pending.Push(d);
            }
        }
    }

    private static bool IsLink(FileSystemInfo i) => i.LinkTarget is not null || i.Attributes.HasFlag(FileAttributes.ReparsePoint);

    private static BevelPagefindException LinkError(string path) =>
        new(Diagnostics.PagefindFailed, $"Pagefind output path contains a link ('{path}'); remove it and export again.");
}
