using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.FileSystemGlobbing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Microsoft.AspNetCore.Http;

namespace Bevel;

/// <summary>
///     A folder of files (images, diagrams, downloads) that live next to your content and are served and exported as
///     they are. Only files matching <see cref="Patterns" /> are ever served or copied; there is no default, so a
///     <c>.md</c> or <c>.cs</c> file is never published by accident.
/// </summary>
/// <param name="Source">Folder to read. Relative paths resolve against the content root; absolute paths are allowed.</param>
/// <param name="RequestPath">
///     URL (and export) prefix, starting with <c>/</c>. A file at <c>Source/a/b.png</c> is served at
///     <c>RequestPath/a/b.png</c>. Never includes the site's <see cref="BevelOptions.PathBase" />.
/// </param>
/// <param name="Patterns">
///     File globs, matched recursively under <see cref="Source" /> (for example <c>*.png</c>, <c>*.svg</c>). A pattern
///     without a <c>/</c> matches at any depth. At least one is required. Matching ignores case.
/// </param>
public sealed record BevelAssetFolder(string Source, string RequestPath, params string[] Patterns);

internal sealed record ResolvedAssetFolder(string Source, string RequestPath, Matcher Matcher)
{
    /// <summary>Request path without a trailing slash ("" for the site root).</summary>
    public string Prefix => RequestPath;

    /// <summary>
    ///     Matching files as (full path, path relative to the source with '/'). Symbolic links and reparse points (files
    ///     and directories) are never followed or listed; <paramref name="onSkippedLink" /> receives each skipped one.
    /// </summary>
    public IEnumerable<(string Full, string Relative)> Files(Action<string>? onSkippedLink = null)
    {
        var relative = new List<string>();
        Walk(Source, "", relative, onSkippedLink);
        foreach (var rel in Matcher.Match(Source, relative).Files.Select(static f => f.Path)
                     .OrderBy(static f => f, StringComparer.Ordinal))
        {
            if (rel.Split('/').Any(static s => s.StartsWith('.'))) continue; // hidden files are never published
            yield return (Path.GetFullPath(Path.Combine(Source, rel.Replace('/', Path.DirectorySeparatorChar))), rel);
        }
    }

    private static void Walk(string dir, string prefix, List<string> files, Action<string>? onSkipped)
    {
        foreach (var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos())
        {
            if (entry.LinkTarget is not null || entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                onSkipped?.Invoke(entry.FullName);
                continue;
            }

            if (entry.Name.StartsWith('.')) continue;
            if (entry is DirectoryInfo) Walk(entry.FullName, prefix + entry.Name + "/", files, onSkipped);
            else files.Add(prefix + entry.Name);
        }
    }

    /// <summary>True when the file lies under the source and neither it nor a directory below the source is a link.</summary>
    public bool IsSafeFile(string relative)
    {
        var full = Path.GetFullPath(Path.Combine(Source, relative.Replace('/', Path.DirectorySeparatorChar)));
        return BevelOutputSafety.IsSameOrUnder(Source, full) && !BevelOutputSafety.PassesThroughLink(Source, full);
    }

    public string OutputPath(string relative) => (Prefix.Length == 0 ? "" : Prefix.TrimStart('/') + "/") + relative;
}

internal static class BevelAssetFolders
{
    public static IReadOnlyList<ResolvedAssetFolder> Resolve(BevelOptions options, string contentRoot,
        IEnumerable<string?> webRoots)
    {
        var roots = webRoots.Where(static r => !string.IsNullOrWhiteSpace(r)).Select(static r => r!).ToList();
        var list = new List<ResolvedAssetFolder>();
        for (var i = 0; i < options.AssetFolders.Count; i++)
        {
            var folder = options.AssetFolders[i]
                         ?? throw new InvalidOperationException($"BevelOptions.AssetFolders[{i}] is null.");
            var label =
                $"BevelOptions.AssetFolders[{i}] (Source '{folder.Source}', RequestPath '{folder.RequestPath}')";

            if (string.IsNullOrWhiteSpace(folder.Source))
                throw new InvalidOperationException($"{label}: Source is required.");
            var source = Path.GetFullPath(Path.IsPathRooted(folder.Source)
                ? folder.Source
                : Path.Combine(contentRoot, folder.Source));
            if (!Directory.Exists(source))
                throw new InvalidOperationException($"{label}: the source directory '{source}' does not exist.");

            var request = NormalizeRequestPath(folder.RequestPath, label);

            if (folder.Patterns is null || folder.Patterns.Length == 0 ||
                folder.Patterns.Any(string.IsNullOrWhiteSpace))
                throw new InvalidOperationException(
                    $"{label}: at least one non-empty file pattern is required (for example \"*.png\"). There is no default, so files such as .md or .cs are never published by accident.");

            var matcher = new Matcher(StringComparison.OrdinalIgnoreCase);
            foreach (var raw in folder.Patterns)
            {
                var p = raw.Trim().Replace('\\', '/');
                if (p.StartsWith('/') || p.Split('/').Any(static s => s == ".."))
                    throw new InvalidOperationException(
                        $"{label}: pattern '{raw}' must be relative to the source and must not contain '..'.");
                matcher.AddInclude(p.Contains('/') ? p : "**/" + p);
            }

            foreach (var web in roots)
                if (BevelOutputSafety.IsSameOrUnder(web, source) || BevelOutputSafety.IsSameOrUnder(source, web))
                    throw new InvalidOperationException(
                        $"{label}: the source overlaps the web root '{web}', so files would be served twice. Move the asset folder out of wwwroot (files in wwwroot are already served).");

            list.Add(new ResolvedAssetFolder(source, request, matcher));
        }

        return list;
    }

    private static string NormalizeRequestPath(string? value, string label)
    {
        if (string.IsNullOrWhiteSpace(value) || !value.StartsWith('/'))
            throw new InvalidOperationException($"{label}: RequestPath must start with '/'.");
        if (value.IndexOfAny(['?', '#', '\\']) >= 0 || value.Contains("//", StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"{label}: RequestPath must not contain '?', '#', '\\' or empty segments.");
        var trimmed = value.TrimEnd('/');
        if (trimmed.Split('/').Any(static s => s is "." or ".."))
            throw new InvalidOperationException($"{label}: RequestPath must not contain '.' or '..' segments.");
        return trimmed; // "" for "/"
    }
}

/// <summary>Exposes only files matching the folder's patterns; everything else is not found (never listed either).</summary>
internal sealed class BevelFilteringFileProvider(IFileProvider inner, ResolvedAssetFolder folder) : IFileProvider
{
    public IFileInfo GetFileInfo(string subpath)
    {
        var rel = subpath.Replace('\\', '/').TrimStart('/');
        if (rel.Length == 0 || rel.Split('/').Any(static s => s.StartsWith('.')) ||
            !folder.Matcher.Match(rel).HasMatches || !folder.IsSafeFile(rel)) return new NotFoundFileInfo(subpath);
        return inner.GetFileInfo(subpath);
    }

    public IDirectoryContents GetDirectoryContents(string subpath) => NotFoundDirectoryContents.Singleton;

    public IChangeToken Watch(string filter) => NullChangeToken.Singleton;
}

/// <summary>
///     Serves <see cref="BevelOptions.AssetFolders" /> with static-file middleware, in every environment. It runs after
///     the application's own pipeline (so <c>UsePathBase</c> and Bevel pages are handled first); requests no endpoint
///     handled fall through to it.
/// </summary>
internal sealed class BevelAssetStartupFilter(IOptions<BevelOptions> options, IWebHostEnvironment environment)
    : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return app =>
        {
            var o = options.Value;
            o.EffectiveExportParallelism(); // validate at startup
            // Validate at startup, even when nothing is configured later.
            var folders = BevelAssetFolders.Resolve(o, Path.GetFullPath(environment.ContentRootPath),
            [
                environment.WebRootPath, o.StaticAssetsPath is { Length: > 0 } s
                    ? Path.GetFullPath(Path.Combine(environment.ContentRootPath, s))
                    : null
            ]);
            next(app);
            foreach (var folder in folders)
                app.UseStaticFiles(new StaticFileOptions
                {
                    FileProvider = new BevelFilteringFileProvider(new PhysicalFileProvider(folder.Source), folder),
                    RequestPath = folder.RequestPath
                });
        };
    }
}
