using System.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Strop;

/// <summary>
/// Summary of a static site export run.
/// </summary>
public sealed record StropExportResult(
    string OutputDirectory,
    IReadOnlyList<StropExportedFile> Files,
    int AssetsCopied,
    TimeSpan Elapsed);

/// <summary>A single file written by a static site export.</summary>
/// <param name="Route">The route the file was rendered from.</param>
/// <param name="RelativePath">Path relative to the output directory.</param>
/// <param name="FullPath">Absolute path on disk.</param>
/// <param name="ByteCount">Size in bytes.</param>
public sealed record StropExportedFile(
    string Route,
    string RelativePath,
    string FullPath,
    long ByteCount);

/// <summary>
/// Materializes all registered Strop static endpoints into HTML/XML/JSON files on disk
/// and copies static assets (such as CSS, JS, and images from <c>wwwroot</c>).
/// </summary>
internal sealed class StropStaticExporter
{
    private readonly IServiceProvider _services;
    private readonly StropEndpointRegistry _registry;
    private readonly IHostEnvironment _environment;
    private readonly StropOptions _options;
    private readonly ILogger<StropStaticExporter> _logger;

    public StropStaticExporter(
        IServiceProvider services,
        StropEndpointRegistry registry,
        IHostEnvironment environment,
        IOptions<StropOptions> options,
        ILogger<StropStaticExporter> logger)
    {
        _services = services;
        _registry = registry;
        _environment = environment;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<StropExportResult> ExportAsync(
        string? outputDirectory = null,
        CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        var contentRoot = Path.GetFullPath(_environment.ContentRootPath);
        var webRoot = ResolveWebRoot(contentRoot);
        var targetRoot = ResolveOutputDirectory(outputDirectory ?? _options.OutputPath, contentRoot, webRoot);
        var assetsSource = ResolveStaticAssetsDirectory(contentRoot, webRoot);
        var isWebRoot = StropOutputSafety.SamePath(targetRoot, webRoot);

        // 1. Refuse dangerous output directories before anything else happens.
        var protectedRoots = new List<string> { webRoot };
        if (assetsSource is not null) protectedRoots.Add(assetsSource);
        StropOutputSafety.EnsureSafeOutputDirectory(targetRoot, contentRoot, protectedRoots, isWebRoot);

        // 2. Fail closed on routes that require authorization on the live app.
        var exportable = await CheckAuthorizationAsync();

        // Scoping: one scope expands every mapping; every page renders in its own fresh scope (one request per page).
        // Everything is rendered and every path validated in memory BEFORE the output directory is touched, so a failed
        // export leaves existing output intact.
        await using var expansionScope = _services.CreateAsyncScope();
        var known = new Dictionary<StropEndpointRegistration, HashSet<string>>();
        var entries = new List<StropStaticRouteEntry>();
        foreach (var registration in _registry.Registrations)
        {
            var expanded = await registration.ExpandAsync(expansionScope.ServiceProvider, cancellationToken);
            known[registration] = new HashSet<string>(expanded.Select(static e => e.Route), StringComparer.OrdinalIgnoreCase);
            if (exportable.Contains(registration))
            {
                entries.AddRange(expanded);
            }
        }
        expansionScope.ServiceProvider.GetRequiredService<StropExportState>().Activate(known);

        var writtenRelativePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var planned = new List<PlannedFile>(entries.Count);

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var relativePath = StropOutputPathResolver.ResolveRelativeFilePath(entry.Route, _options.OutputStyle);
            if (!writtenRelativePaths.Add(relativePath))
            {
                throw new InvalidOperationException(
                    $"Duplicate static output path '{relativePath}' produced for route '{entry.Route}'.");
            }

            var fullPath = Path.GetFullPath(Path.Combine(targetRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
            StropOutputSafety.EnsureContained(targetRoot, fullPath, entry.Route);

            await using var scope = _services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<StropExportState>().Activate(known);
            var httpContext = new DefaultHttpContext
            {
                RequestServices = scope.ServiceProvider,
                RequestAborted = cancellationToken
            };
            httpContext.Request.Method = HttpMethods.Get;
            httpContext.Request.Path = entry.Route;
            await using var bodyStream = new MemoryStream();
            httpContext.Response.Body = bodyStream;

            var result = await entry.ExecuteAsync(scope.ServiceProvider, httpContext, cancellationToken);
            await result.ExecuteAsync(httpContext);

            planned.Add(new PlannedFile(entry.Route, relativePath, fullPath, bodyStream.ToArray(), null,
                new StropOutputManifest.FileMeta(httpContext.Response.StatusCode, httpContext.Response.ContentType)));
        }

        var pageCount = planned.Count;

        // Assets are copied only when exporting somewhere other than the web root (where they already live).
        if (_options.CopyStaticAssets && !isWebRoot && assetsSource is not null && Directory.Exists(assetsSource)
            && !StropOutputSafety.IsSameOrUnder(assetsSource, targetRoot))
        {
            foreach (var file in Directory.GetFiles(assetsSource, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(assetsSource, file).Replace('\\', '/');
                if (writtenRelativePaths.Contains(rel) || rel == StropOutputManifest.FileName)
                {
                    continue;
                }
                var dest = Path.GetFullPath(Path.Combine(targetRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
                StropOutputSafety.EnsureContained(targetRoot, dest, rel);
                planned.Add(new PlannedFile(rel, rel, dest, null, file, null));
            }
        }

        // 3. Take the directory lock, then compare with the previous manifest: Strop only replaces or deletes files it wrote
        //    and that are still unmodified. Anything else fails the export before a single byte is written.
        Directory.CreateDirectory(targetRoot);
        await using var directoryLock = StropOutputManifest.AcquireLock(targetRoot);

        var previous = StropOutputManifest.Load(targetRoot);
        var conflicts = new List<string>();
        var modified = new List<string>();
        var plannedPaths = new HashSet<string>(planned.Select(static f => f.Relative), StringComparer.Ordinal);
        var desiredHashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in planned)
        {
            StropOutputSafety.EnsureNoLinks(targetRoot, file.FullPath, file.Route);
            desiredHashes[file.Relative] = file.AssetSource is not null
                ? StropOutputManifest.HashFile(file.AssetSource)
                : StropOutputManifest.Hash(file.Bytes!);

            if (Directory.Exists(file.FullPath))
            {
                conflicts.Add($"{file.Relative} (is a directory)");
                continue;
            }
            if (!File.Exists(file.FullPath))
            {
                continue;
            }

            var currentHash = StropOutputManifest.HashFile(file.FullPath);
            if (currentHash == desiredHashes[file.Relative])
            {
                continue; // already exactly what we would write (adopted if it was not ours)
            }

            if (previous.TryGetValue(file.Relative, out var recorded))
            {
                if (currentHash != recorded)
                {
                    modified.Add(file.Relative);
                }
            }
            else
            {
                conflicts.Add(file.AssetSource is not null ? $"{file.Relative} (asset copied from the static assets directory)" : $"{file.Relative} (route {file.Route})");
            }
        }

        if (_options.CleanOutputDirectory)
        {
            foreach (var (rel, recorded) in previous)
            {
                var full = Path.GetFullPath(Path.Combine(targetRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
                if (StropOutputSafety.PassesThroughLink(targetRoot, full))
                {
                    continue; // never followed (and never deleted) by cleanup
                }
                if (!plannedPaths.Contains(rel) && File.Exists(full) && StropOutputManifest.HashFile(full) != recorded)
                {
                    modified.Add(rel + " (no longer produced; would be deleted)");
                }
            }
        }

        if (conflicts.Count > 0 || modified.Count > 0)
        {
            var message = new System.Text.StringBuilder("Static export refused. Nothing was written.\n");
            if (conflicts.Count > 0)
            {
                message.Append($"{conflicts.Count} file(s) in '{targetRoot}' already exist and were not written by Strop, so they would be overwritten:\n");
                conflicts.ForEach(c => message.Append($"  - {c}\n"));
                message.Append("Rename the route or the file, delete the file, or add .ExcludeFromStaticExport() to the route.\n");
            }
            if (modified.Count > 0)
            {
                message.Append($"{modified.Count} file(s) Strop wrote earlier were modified since, so replacing or deleting them would lose those changes:\n");
                modified.ForEach(m => message.Append($"  - {m}\n"));
                message.Append("Restore them to what Strop wrote, delete them, or move your edits elsewhere (exported files are regenerated on every export).\n");
            }
            throw new InvalidOperationException(message.ToString().TrimEnd());
        }

        // 4. Write atomically (temp file + rename).
        var manifest = new Dictionary<string, string>(StringComparer.Ordinal);
        var manifestMeta = new Dictionary<string, StropOutputManifest.FileMeta>(StringComparer.Ordinal);
        var exportedFiles = new List<StropExportedFile>(pageCount);
        var assetsCopied = 0;
        foreach (var file in planned)
        {
            StropOutputSafety.EnsureNoLinks(targetRoot, file.FullPath, file.Route);
            Directory.CreateDirectory(Path.GetDirectoryName(file.FullPath)!);
            StropOutputSafety.EnsureNoLinks(targetRoot, file.FullPath, file.Route);

            var unchanged = File.Exists(file.FullPath) && StropOutputManifest.HashFile(file.FullPath) == desiredHashes[file.Relative];
            if (file.AssetSource is not null)
            {
                if (!unchanged)
                {
                    StropOutputManifest.CopyAtomic(file.AssetSource, file.FullPath);
                }
                assetsCopied++;
                manifest[file.Relative] = desiredHashes[file.Relative];
                continue;
            }

            var bytes = file.Bytes!;
            if (!unchanged)
            {
                StropOutputManifest.WriteAtomic(file.FullPath, bytes);
            }
            manifest[file.Relative] = desiredHashes[file.Relative];
            if (file.Meta is not null) manifestMeta[file.Relative] = file.Meta;
            exportedFiles.Add(new StropExportedFile(file.Route, file.Relative, file.FullPath, bytes.LongLength));
        }

        // 5. Remove files Strop wrote last time but did not produce now (only those, verified unmodified), then empty directories.
        foreach (var (rel, hash) in previous)
        {
            if (manifest.ContainsKey(rel))
            {
                continue;
            }
            if (!_options.CleanOutputDirectory)
            {
                manifest[rel] = hash; // keep owning it without deleting
                continue;
            }
            StropOutputManifest.DeleteStale(targetRoot, rel);
        }

        StropOutputManifest.Save(targetRoot, manifest, manifestMeta);

        sw.Stop();
        _logger.LogInformation(
            "Strop exported {PageCount} static files and {AssetCount} assets to '{OutputDir}' in {ElapsedMs}ms.",
            exportedFiles.Count,
            assetsCopied,
            targetRoot,
            sw.ElapsedMilliseconds);

        return new StropExportResult(targetRoot, exportedFiles, assetsCopied, sw.Elapsed);
    }

    private sealed record PlannedFile(string Route, string Relative, string FullPath, byte[]? Bytes, string? AssetSource, StropOutputManifest.FileMeta? Meta);

    /// <summary>
    /// Fail-closed authorization check. Returns the registrations to export; throws one error listing every protected route unless
    /// it is excluded (<c>ExcludeFromStaticExport()</c>) or explicitly allowed (<c>AllowStaticExport()</c>, which logs a warning).
    /// </summary>
    private async Task<HashSet<StropEndpointRegistration>> CheckAuthorizationAsync()
    {
        var hasFallback = await StropAuthorization.HasFallbackPolicyAsync(_services);
        var exportable = new HashSet<StropEndpointRegistration>();
        var blocked = new List<string>();
        foreach (var registration in _registry.Registrations)
        {
            var endpoints = registration.EndpointSource?.Invoke();
            if (endpoints is null)
            {
                exportable.Add(registration);
                continue;
            }

            var behaviors = endpoints.SelectMany(static e => e.Metadata.GetOrderedMetadata<StropExportMetadata>()).Select(static m => m.Behavior).ToList();
            if (behaviors.Contains(StropExportBehavior.Exclude))
            {
                continue;
            }

            var protectedOnLiveApp = endpoints.Any(e => StropAuthorization.RequiresAuthorization(e, hasFallback));
            if (!protectedOnLiveApp)
            {
                exportable.Add(registration);
            }
            else if (behaviors.Contains(StropExportBehavior.AllowProtected))
            {
                _logger.LogWarning(
                    "Exporting {Route} which requires authorization on the live app because AllowStaticExport() was applied; the exported static files are public and have no authorization.",
                    registration.Pattern);
                exportable.Add(registration);
            }
            else
            {
                blocked.Add(registration.Pattern);
            }
        }

        if (blocked.Count > 0)
        {
            throw new InvalidOperationException(
                $"Static export refused: {blocked.Count} route(s) require authorization on the live app (RequireAuthorization()/[Authorize] metadata or an AuthorizationOptions.FallbackPolicy), and static files cannot enforce it:\n" +
                string.Concat(blocked.Select(r => $"  - {r}\n")) +
                "Nothing was written. Fix each route: .ExcludeFromStaticExport() to skip it in the export (it is still served live), " +
                ".AllowStaticExport() to publish it anyway (the exported file is public), or .AllowAnonymous() if it is public.");
        }

        return exportable;
    }

    private string ResolveWebRoot(string contentRoot)
    {
        var web = _services.GetService<IWebHostEnvironment>()?.WebRootPath;
        return Path.GetFullPath(string.IsNullOrWhiteSpace(web) ? Path.Combine(contentRoot, "wwwroot") : web);
    }

    /// <summary>The configured/explicit output directory, or the web root when none is configured.</summary>
    private static string ResolveOutputDirectory(string? configuredPath, string contentRoot, string webRoot)
    {
        if (string.IsNullOrWhiteSpace(configuredPath))
        {
            return webRoot;
        }

        var path = Path.IsPathRooted(configuredPath) ? configuredPath : Path.Combine(contentRoot, configuredPath);
        return Path.GetFullPath(path);
    }

    private string? ResolveStaticAssetsDirectory(string contentRoot, string webRoot)
    {
        if (!string.IsNullOrWhiteSpace(_options.StaticAssetsPath))
        {
            return Path.IsPathRooted(_options.StaticAssetsPath)
                ? Path.GetFullPath(_options.StaticAssetsPath)
                : Path.GetFullPath(Path.Combine(contentRoot, _options.StaticAssetsPath));
        }

        return Directory.Exists(webRoot) ? webRoot : null;
    }
}
