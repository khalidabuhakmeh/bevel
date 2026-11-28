using System.Diagnostics;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>
///     Summary of a static site export run.
/// </summary>
public sealed record BevelExportResult(
    string OutputDirectory,
    IReadOnlyList<BevelExportedFile> Files,
    int AssetsCopied,
    TimeSpan Elapsed);

/// <summary>A single file written by a static site export.</summary>
/// <param name="Route">The route the file was rendered from.</param>
/// <param name="RelativePath">Path relative to the output directory.</param>
/// <param name="FullPath">Absolute path on disk.</param>
/// <param name="ByteCount">Size in bytes.</param>
public sealed record BevelExportedFile(
    string Route,
    string RelativePath,
    string FullPath,
    long ByteCount);

/// <summary>
///     Materializes all registered Bevel static endpoints into HTML/XML/JSON files on disk
///     and copies static assets (such as CSS, JS, and images from <c>wwwroot</c>).
/// </summary>
internal sealed class BevelStaticExporter
{
    private readonly IHostEnvironment _environment;
    private readonly ILogger<BevelStaticExporter> _logger;
    private readonly BevelOptions _options;
    private readonly BevelEndpointRegistry _registry;
    private readonly IServiceProvider _services;

    public BevelStaticExporter(
        IServiceProvider services,
        BevelEndpointRegistry registry,
        IHostEnvironment environment,
        IOptions<BevelOptions> options,
        ILogger<BevelStaticExporter> logger)
    {
        _services = services;
        _registry = registry;
        _environment = environment;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<BevelExportResult> ExportAsync(
        string? outputDirectory = null,
        CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        var contentRoot = Path.GetFullPath(_environment.ContentRootPath);
        var webRoot = ResolveWebRoot(contentRoot);
        var targetRoot = ResolveOutputDirectory(outputDirectory ?? _options.OutputPath, contentRoot, webRoot);
        var assetsSource = ResolveStaticAssetsDirectory(contentRoot, webRoot);
        var isWebRoot = BevelOutputSafety.SamePath(targetRoot, webRoot);

        // 1. Refuse dangerous output directories before anything else happens.
        var protectedRoots = new List<string> { webRoot };
        if (assetsSource is not null) protectedRoots.Add(assetsSource);
        BevelOutputSafety.EnsureSafeOutputDirectory(targetRoot, contentRoot, protectedRoots, isWebRoot);

        // 2. Fail closed on routes that require authorization on the live app.
        var exportable = await CheckAuthorizationAsync();

        // Scoping: one scope expands every mapping; every page renders in its own fresh scope (one request per page).
        // Everything is rendered and every path validated in memory BEFORE the output directory is touched, so a failed
        // export leaves existing output intact.
        await using var expansionScope = _services.CreateAsyncScope();
        var known = new Dictionary<BevelEndpointRegistration, HashSet<string>>();
        var entries = new List<BevelStaticRouteEntry>();
        foreach (var registration in _registry.Registrations)
        {
            var expanded = await registration.ExpandAsync(expansionScope.ServiceProvider, cancellationToken);
            known[registration] =
                new HashSet<string>(expanded.Select(static e => e.Route), StringComparer.OrdinalIgnoreCase);
            if (exportable.Contains(registration)) entries.AddRange(expanded);
        }

        expansionScope.ServiceProvider.GetRequiredService<BevelExportState>().Activate(known);

        var writtenRelativePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var planned = new List<PlannedFile>(entries.Count);

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var relativePath = BevelOutputPathResolver.ResolveRelativeFilePath(entry.Route, _options.OutputStyle);
            if (!writtenRelativePaths.Add(relativePath))
                throw new InvalidOperationException(
                    $"Duplicate static output path '{relativePath}' produced for route '{entry.Route}'.");

            var fullPath =
                Path.GetFullPath(Path.Combine(targetRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
            BevelOutputSafety.EnsureContained(targetRoot, fullPath, entry.Route);

            await using var scope = _services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<BevelExportState>().Activate(known);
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
                new BevelOutputManifest.FileMeta(httpContext.Response.StatusCode, httpContext.Response.ContentType)));
        }

        var pageCount = planned.Count;

        // Assets are copied only when exporting somewhere other than the web root (where they already live).
        if (_options.CopyStaticAssets && !isWebRoot && assetsSource is not null && Directory.Exists(assetsSource)
            && !BevelOutputSafety.IsSameOrUnder(assetsSource, targetRoot))
            foreach (var file in Directory.GetFiles(assetsSource, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(assetsSource, file).Replace('\\', '/');
                if (writtenRelativePaths.Contains(rel) || rel == BevelOutputManifest.FileName) continue;
                var dest = Path.GetFullPath(Path.Combine(targetRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
                BevelOutputSafety.EnsureContained(targetRoot, dest, rel);
                planned.Add(new PlannedFile(rel, rel, dest, null, file, null));
            }

        // 3. Take the directory lock, then compare with the previous manifest: Bevel only replaces or deletes files it wrote
        //    and that are still unmodified. Anything else fails the export before a single byte is written.
        Directory.CreateDirectory(targetRoot);
        await using var directoryLock = BevelOutputManifest.AcquireLock(targetRoot);

        var previous = BevelOutputManifest.Load(targetRoot);
        var conflicts = new List<string>();
        var modified = new List<string>();
        var plannedPaths = new HashSet<string>(planned.Select(static f => f.Relative), StringComparer.Ordinal);
        var desiredHashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in planned)
        {
            BevelOutputSafety.EnsureNoLinks(targetRoot, file.FullPath, file.Route);
            desiredHashes[file.Relative] = file.AssetSource is not null
                ? BevelOutputManifest.HashFile(file.AssetSource)
                : BevelOutputManifest.Hash(file.Bytes!);

            if (Directory.Exists(file.FullPath))
            {
                conflicts.Add($"{file.Relative} (is a directory)");
                continue;
            }

            if (!File.Exists(file.FullPath)) continue;

            var currentHash = BevelOutputManifest.HashFile(file.FullPath);
            if (currentHash ==
                desiredHashes
                    [file.Relative]) continue; // already exactly what we would write (adopted if it was not ours)

            if (previous.TryGetValue(file.Relative, out var recorded))
            {
                if (currentHash != recorded) modified.Add(file.Relative);
            }
            else
            {
                conflicts.Add(file.AssetSource is not null
                    ? $"{file.Relative} (asset copied from the static assets directory)"
                    : $"{file.Relative} (route {file.Route})");
            }
        }

        if (_options.CleanOutputDirectory)
            foreach (var (rel, recorded) in previous)
            {
                var full = Path.GetFullPath(Path.Combine(targetRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
                if (BevelOutputSafety.PassesThroughLink(targetRoot,
                        full)) continue; // never followed (and never deleted) by cleanup
                if (!plannedPaths.Contains(rel) && File.Exists(full) && BevelOutputManifest.HashFile(full) != recorded)
                    modified.Add(rel + " (no longer produced; would be deleted)");
            }

        if (conflicts.Count > 0 || modified.Count > 0)
        {
            var message = new StringBuilder("Static export refused. Nothing was written.\n");
            if (conflicts.Count > 0)
            {
                message.Append(
                    $"{conflicts.Count} file(s) in '{targetRoot}' already exist and were not written by Bevel, so they would be overwritten:\n");
                conflicts.ForEach(c => message.Append($"  - {c}\n"));
                message.Append(
                    "Rename the route or the file, delete the file, or add .ExcludeFromStaticExport() to the route.\n");
            }

            if (modified.Count > 0)
            {
                message.Append(
                    $"{modified.Count} file(s) Bevel wrote earlier were modified since, so replacing or deleting them would lose those changes:\n");
                modified.ForEach(m => message.Append($"  - {m}\n"));
                message.Append(
                    "Restore them to what Bevel wrote, delete them, or move your edits elsewhere (exported files are regenerated on every export).\n");
            }

            throw new InvalidOperationException(message.ToString().TrimEnd());
        }

        // 4. Write atomically (temp file + rename).
        var manifest = new Dictionary<string, string>(StringComparer.Ordinal);
        var manifestMeta = new Dictionary<string, BevelOutputManifest.FileMeta>(StringComparer.Ordinal);
        var exportedFiles = new List<BevelExportedFile>(pageCount);
        var assetsCopied = 0;
        foreach (var file in planned)
        {
            BevelOutputSafety.EnsureNoLinks(targetRoot, file.FullPath, file.Route);
            Directory.CreateDirectory(Path.GetDirectoryName(file.FullPath)!);
            BevelOutputSafety.EnsureNoLinks(targetRoot, file.FullPath, file.Route);

            var unchanged = File.Exists(file.FullPath) &&
                            BevelOutputManifest.HashFile(file.FullPath) == desiredHashes[file.Relative];
            if (file.AssetSource is not null)
            {
                if (!unchanged) BevelOutputManifest.CopyAtomic(file.AssetSource, file.FullPath);
                assetsCopied++;
                manifest[file.Relative] = desiredHashes[file.Relative];
                continue;
            }

            var bytes = file.Bytes!;
            if (!unchanged) BevelOutputManifest.WriteAtomic(file.FullPath, bytes);
            manifest[file.Relative] = desiredHashes[file.Relative];
            if (file.Meta is not null) manifestMeta[file.Relative] = file.Meta;
            exportedFiles.Add(new BevelExportedFile(file.Route, file.Relative, file.FullPath, bytes.LongLength));
        }

        // 5. Remove files Bevel wrote last time but did not produce now (only those, verified unmodified), then empty directories.
        foreach (var (rel, hash) in previous)
        {
            if (manifest.ContainsKey(rel)) continue;
            if (!_options.CleanOutputDirectory)
            {
                manifest[rel] = hash; // keep owning it without deleting
                continue;
            }

            BevelOutputManifest.DeleteStale(targetRoot, rel);
        }

        BevelOutputManifest.Save(targetRoot, manifest, manifestMeta);

        sw.Stop();
        _logger.LogInformation(
            "Bevel exported {PageCount} static files and {AssetCount} assets to '{OutputDir}' in {ElapsedMs}ms.",
            exportedFiles.Count,
            assetsCopied,
            targetRoot,
            sw.ElapsedMilliseconds);

        return new BevelExportResult(targetRoot, exportedFiles, assetsCopied, sw.Elapsed);
    }

    /// <summary>
    ///     Fail-closed authorization check. Returns the registrations to export; throws one error listing every protected
    ///     route unless
    ///     it is excluded (<c>ExcludeFromStaticExport()</c>) or explicitly allowed (<c>AllowStaticExport()</c>, which logs a
    ///     warning).
    /// </summary>
    private async Task<HashSet<BevelEndpointRegistration>> CheckAuthorizationAsync()
    {
        var hasFallback = await BevelAuthorization.HasFallbackPolicyAsync(_services);
        var exportable = new HashSet<BevelEndpointRegistration>();
        var blocked = new List<string>();
        foreach (var registration in _registry.Registrations)
        {
            var endpoints = registration.EndpointSource?.Invoke();
            if (endpoints is null)
            {
                exportable.Add(registration);
                continue;
            }

            var behaviors = endpoints.SelectMany(static e => e.Metadata.GetOrderedMetadata<BevelExportMetadata>())
                .Select(static m => m.Behavior).ToList();
            if (behaviors.Contains(BevelExportBehavior.Exclude)) continue;

            var protectedOnLiveApp = endpoints.Any(e => BevelAuthorization.RequiresAuthorization(e, hasFallback));
            if (!protectedOnLiveApp)
            {
                exportable.Add(registration);
            }
            else if (behaviors.Contains(BevelExportBehavior.AllowProtected))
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
            throw new InvalidOperationException(
                $"Static export refused: {blocked.Count} route(s) require authorization on the live app (RequireAuthorization()/[Authorize] metadata or an AuthorizationOptions.FallbackPolicy), and static files cannot enforce it:\n" +
                string.Concat(blocked.Select(r => $"  - {r}\n")) +
                "Nothing was written. Fix each route: .ExcludeFromStaticExport() to skip it in the export (it is still served live), " +
                ".AllowStaticExport() to publish it anyway (the exported file is public), or .AllowAnonymous() if it is public.");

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
        if (string.IsNullOrWhiteSpace(configuredPath)) return webRoot;

        var path = Path.IsPathRooted(configuredPath) ? configuredPath : Path.Combine(contentRoot, configuredPath);
        return Path.GetFullPath(path);
    }

    private string? ResolveStaticAssetsDirectory(string contentRoot, string webRoot)
    {
        if (!string.IsNullOrWhiteSpace(_options.StaticAssetsPath))
            return Path.IsPathRooted(_options.StaticAssetsPath)
                ? Path.GetFullPath(_options.StaticAssetsPath)
                : Path.GetFullPath(Path.Combine(contentRoot, _options.StaticAssetsPath));

        return Directory.Exists(webRoot) ? webRoot : null;
    }

    private sealed record PlannedFile(
        string Route,
        string Relative,
        string FullPath,
        byte[]? Bytes,
        string? AssetSource,
        BevelOutputManifest.FileMeta? Meta);
}
