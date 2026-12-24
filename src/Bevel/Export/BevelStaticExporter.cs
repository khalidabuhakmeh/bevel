using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileSystemGlobbing;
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
/// <param name="ContentType">
///     The content type the route responded with (<c>text/html; charset=utf-8</c>, <c>text/calendar; charset=utf-8</c>, …);
///     also recorded in <c>.bevel-output.json</c>.
/// </param>
public sealed record BevelExportedFile(
    string Route,
    string RelativePath,
    string FullPath,
    long ByteCount,
    string? ContentType = null);

/// <summary>
///     Materializes all registered Bevel static endpoints into HTML/XML/JSON files on disk
///     and copies static assets (such as CSS, JS, and images from <c>wwwroot</c>).
/// </summary>
internal sealed class BevelStaticExporter
{
    private readonly IHostEnvironment _environment;
    private readonly ILogger<BevelStaticExporter> _logger;
    private readonly IReadOnlyList<string> _dataEnvironments;
    private readonly BevelOptions _options;
    private readonly BevelEndpointRegistry _registry;
    private readonly IServiceProvider _services;
    private readonly IBevelAssetTransform[] _assetTransforms;

    public BevelStaticExporter(
        IServiceProvider services,
        BevelEndpointRegistry registry,
        IHostEnvironment environment,
        IOptions<BevelOptions> options,
        ILogger<BevelStaticExporter> logger,
        IEnumerable<BevelDataBuildEnvironment>? dataEnvironments = null,
        IEnumerable<IBevelAssetTransform>? assetTransforms = null)
    {
        _assetTransforms = assetTransforms?.ToArray() ?? [];
        _dataEnvironments = dataEnvironments?.Select(static e => e.Name).Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList() ?? [];
        _services = services;
        _registry = registry;
        _environment = environment;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    ///     Seam: decides whether a directory's file system is case-sensitive. Defaults to probing the directory with a
    ///     temporary file; tests replace it to force either mode.
    /// </summary>
    internal Func<string, bool> IsCaseSensitiveDirectory { get; set; } = BevelOutputSafety.ProbeCaseSensitive;

    /// <summary>What the last export in this process did; null before the first one.</summary>
    internal BevelExportStats? LastExport
    {
        get => Volatile.Read(ref _lastExport);
        private set => Volatile.Write(ref _lastExport, value);
    }

    private BevelExportStats? _lastExport;

    /// <summary>
    ///     Runs an export. Phases, in order: locations and safety, authorization, expand mappings, plan and validate every
    ///     output path (nothing rendered yet), render pages (in parallel up to
    ///     <see cref="BevelOptions.ExportParallelism" />) into the staging directory, verify against the previous manifest
    ///     under the directory lock, commit, then clean up stale files and write the manifest.
    /// </summary>
    public async Task<BevelExportResult> ExportAsync(
        string? outputDirectory = null,
        CancellationToken cancellationToken = default)
    {
        using var inProgress = _services.GetService<BevelExportProgress>()?.Begin();
        return await ExportCoreAsync(outputDirectory, cancellationToken);
    }

    private async Task<BevelExportResult> ExportCoreAsync(string? outputDirectory, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var parallelism = _options.EffectiveExportParallelism();
        // Conventions (RequireAuthorization, ExcludeFromStaticExport) may have been added after an earlier lookup cached the
        // endpoints. Read them fresh once per export; the authorization check and the excluded snapshot rely on it.
        _registry.InvalidateEndpointCache();
        WarnIfDevelopmentData();

        // 1. Refuse dangerous output directories before anything else happens.
        var locations = ResolveLocations(outputDirectory);

        // 2. Fail closed on routes that require authorization on the live app.
        var exportable = await CheckAuthorizationAsync();

        // Every page is rendered into a staging directory next to the output directory (only metadata stays in memory) and
        // every path validated BEFORE any page renders and before the output directory is touched, so a failed export
        // leaves existing output intact.
        using var staging = BevelExportStaging.Create(locations.TargetRoot,
            [
                locations.WebRoot, locations.AssetsSource,
                .. BevelAssetFolders
                    .Resolve(_options, locations.ContentRoot, [locations.WebRoot, locations.AssetsSource])
                    .Select(static f => f.Source)
            ],
            _logger);

        // 3. Expand every mapping into concrete routes (one scope).
        var expansion = await ExpandMappingsAsync(exportable, cancellationToken);

        // 4. Plan and validate every output path; allocate staging paths. Sequential and deterministic.
        var plan = PlanOutputs(locations, expansion, staging, cancellationToken);

        await TransformAssetsAsync(plan, staging, parallelism, cancellationToken);

        // 4b & 4c. Render fingerprintable routes and fingerprint matched assets before Razor pages run.
        IReadOnlyDictionary<string, string>? fingerprints = null;
        PlannedFile[] renderedAssetRoutes = [];
        List<PageJob> remainingPageJobs = plan.Pages;
        if (_options.Fingerprinting.Enabled)
        {
            var fpMatcher = BevelAssetFingerprinter.CreateMatcher(_options.Fingerprinting);
            var fpExcludeMatcher = BevelAssetFingerprinter.CreateExcludeMatcher(_options.Fingerprinting);
            var fingerprintRouteJobs = new List<PageJob>();
            remainingPageJobs = new List<PageJob>(plan.Pages.Count);
            foreach (var job in plan.Pages)
                if (ShouldFingerprintRoute(job.Fingerprint, job.Relative, fpMatcher, fpExcludeMatcher))
                    fingerprintRouteJobs.Add(job);
                else
                    remainingPageJobs.Add(job);

            renderedAssetRoutes = await RenderPagesAsync(fingerprintRouteJobs, expansion, null, parallelism, cancellationToken);
            (fingerprints, renderedAssetRoutes) = await FingerprintAssetsAsync(
                locations, plan, remainingPageJobs, renderedAssetRoutes, fpMatcher, staging, cancellationToken);
        }

        // 5. Render pages.
        var renderedRemainingPages = await RenderPagesAsync(remainingPageJobs, expansion, fingerprints, parallelism, cancellationToken);
        PlannedFile[] pages = renderedAssetRoutes.Length == 0
            ? renderedRemainingPages
            : [.. renderedAssetRoutes, .. renderedRemainingPages];
        var planned = new List<PlannedFile>(pages.Length + plan.Extras.Count);
        planned.AddRange(pages);
        planned.AddRange(plan.Extras);
        await ContributeFilesAsync(locations, plan, pages, planned, staging, expansion, cancellationToken);
        FailurePoint?.Invoke("contributions-snapshotted", 0);
        // File-vs-directory conflicts across every route, asset and contribution (also without contributors).
        var casePrefixConflicts = FindPrefixConflicts(planned);
        cancellationToken.ThrowIfCancellationRequested();

        // 6. Take the directory lock, check case collisions, and compare with the previous manifest: Bevel only replaces or
        //    deletes files it wrote and that are still unmodified. Anything else fails the export before a single byte is
        //    written.
        EnsureTargetNotRedirected(locations);
        Directory.CreateDirectory(locations.TargetRoot);
        await using var directoryLock = BevelOutputManifest.AcquireLock(locations.TargetRoot);
        EnsureTargetNotRedirected(locations); // nothing but the lock file has been written; see the method's remarks
        ReportCaseCollisions(locations.TargetRoot, plan.CaseCollisions);
        ReportCasePrefixConflicts(locations.TargetRoot, casePrefixConflicts);
        var previous = BevelOutputManifest.Load(locations.TargetRoot);
        // An interrupted export left a journal: any hash it lists is Bevel's own, so a half-finished commit is repaired.
        var pending = BevelOutputManifest.LoadPending(locations.TargetRoot);
        var hashes = new ExistingFileHashes();
        var desiredHashes = VerifyAgainstPreviousExport(locations.TargetRoot, planned, previous, pending, hashes);

        // 7. Journal first (old + pending + planned hashes), then commit (atomic per file).
        var journal = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        foreach (var (rel, hash) in previous) journal[rel] = new SortedSet<string>(StringComparer.Ordinal) { hash };
        foreach (var (rel, set) in pending)
            if (journal.TryGetValue(rel, out var existing)) existing.UnionWith(set);
            else journal[rel] = new SortedSet<string>(set, StringComparer.Ordinal);
        foreach (var (rel, hash) in desiredHashes)
            if (journal.TryGetValue(rel, out var existing)) existing.Add(hash);
            else journal[rel] = new SortedSet<string>(StringComparer.Ordinal) { hash };
        EnsureTargetNotRedirected(locations);
        BevelOutputManifest.SavePending(locations.TargetRoot, journal);
        EnsureTargetNotRedirected(locations);
        var commit = CommitFiles(locations.TargetRoot, planned, pages.Length, desiredHashes, hashes, FailurePoint);

        // 8. Remove stale files, write the manifest, then drop the journal (last: completes the export), log.
        var deleted = RemoveStaleFiles(locations.TargetRoot, previous, pending, commit.Manifest);
        FailurePoint?.Invoke("before-manifest", 0);
        BevelOutputManifest.Save(locations.TargetRoot, commit.Manifest, commit.ManifestMeta, fingerprints);
        BevelOutputManifest.DeletePending(locations.TargetRoot);
        _services.GetService<BevelProductionFingerprintStore>()?.Invalidate();
        var exportStats = new BevelExportStats(commit.Written, commit.Unchanged, deleted, commit.Bytes);
        LastExport = exportStats;

        sw.Stop();
        _logger.LogInformation(
            "Bevel exported {PageCount} static files and {AssetCount} assets to '{OutputDir}' in {ElapsedMs}ms.",
            commit.Files.Count,
            commit.AssetsCopied,
            locations.TargetRoot,
            sw.ElapsedMilliseconds);
        if (_services.GetService<BevelStatsProvider>() is { } statsProvider)
            await statsProvider.LogIfEnabledAsync(cancellationToken, exportStats);

        var result = new BevelExportResult(locations.TargetRoot, commit.Files, commit.AssetsCopied, sw.Elapsed);
        await RunAfterExportStepsAsync(result, cancellationToken);
        return result;
    }

    /// <summary>
    ///     Runs <see cref="BevelOptions.AfterExport" /> callbacks, then every registered <see cref="IBevelExportStep" />, in
    ///     order. The first failure stops the rest and fails the export; cancellation propagates unchanged.
    /// </summary>
    private async Task RunAfterExportStepsAsync(BevelExportResult result, CancellationToken cancellationToken)
    {
        await using var scope = _services.CreateAsyncScope();
        var steps = scope.ServiceProvider.GetServices<IBevelExportStep>().ToList();
        if (_options.AfterExport.Count == 0 && steps.Count == 0) return;

        var context = new BevelExportContext(result.OutputDirectory, _options.PathBase, _options.SiteUrl,
            result.Files.Select(static f => f.Route).ToList(), result, _services);

        async Task Run(string name, Func<Task> run)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await run();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"Export step {name} failed: {ex.Message} The site was exported to '{result.OutputDirectory}' before the step ran.",
                    ex);
            }
        }

        for (var i = 0; i < _options.AfterExport.Count; i++)
        {
            var callback = _options.AfterExport[i];
            await Run($"BevelOptions.AfterExport[{i}]", () => callback(context, cancellationToken));
        }

        foreach (var step in steps)
            await Run(step.GetType().Name, () => step.RunAsync(context, cancellationToken));
    }

    /// <summary>Test hook: <c>("file-committed", index)</c> after each commit step and <c>("before-manifest", 0)</c>; throwing simulates an interruption.</summary>
    internal Action<string, int>? FailurePoint { get; set; }

    private void WarnIfDevelopmentData()
    {
        if (_dataEnvironments.Any(static e => string.Equals(e, "Development", StringComparison.OrdinalIgnoreCase)))
            _logger.LogWarning(
                "Exporting data built for the 'Development' environment. Build-time code (processors, loaders) ran as Development, so content meant only for Development (such as drafts) may be included. Build with -c Release or set ASPNETCORE_ENVIRONMENT=Production to export production data.");
    }

    /// <summary>
    ///     Defence in depth, NOT a guarantee: fails when the output directory's physical location (after resolving
    ///     symbolic links and reparse points) differs from the one validated at the start of the export, so a link
    ///     retargeted while pages rendered is caught before the lock, journal and commit. A swap in the instant
    ///     between this check and the next filesystem call cannot be detected with path-based .NET APIs.
    /// </summary>
    private static void EnsureTargetNotRedirected(ExportLocations locations)
    {
        var now = BevelOutputSafety.ResolvePhysical(locations.TargetRoot);
        if (!string.Equals(now, locations.TargetPhysical,
                OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"The output directory '{locations.TargetRoot}' resolved to '{locations.TargetPhysical}' when the export started but now resolves to '{now}' (a symbolic link or directory was replaced during the export). Nothing was committed; run the export again.");
    }

    private ExportLocations ResolveLocations(string? outputDirectory)
    {
        var contentRoot = Path.GetFullPath(_environment.ContentRootPath);
        var webRoot = ResolveWebRoot(contentRoot);
        var targetRoot = ResolveOutputDirectory(outputDirectory ?? _options.OutputPath, contentRoot, webRoot);
        var assetsSource = ResolveStaticAssetsDirectory(contentRoot, webRoot);
        var isWebRoot = BevelOutputSafety.SamePath(targetRoot, webRoot);

        var protectedRoots = new List<string> { webRoot };
        if (assetsSource is not null) protectedRoots.Add(assetsSource);
        BevelOutputSafety.EnsureSafeOutputDirectory(targetRoot, contentRoot, protectedRoots, isWebRoot);
        return new ExportLocations(contentRoot, webRoot, targetRoot, assetsSource, isWebRoot,
            BevelOutputSafety.ResolvePhysical(targetRoot));
    }

    /// <summary>
    ///     Expands every mapping in one scope. Records the routes of every mapping (for link validation) and the excluded
    ///     mappings; both are read-only afterwards and shared by every page's scope.
    /// </summary>
    private async Task<Expansion> ExpandMappingsAsync(HashSet<BevelEndpointRegistration> exportable,
        CancellationToken cancellationToken)
    {
        await using var expansionScope = _services.CreateAsyncScope();
        var known = new Dictionary<BevelEndpointRegistration, HashSet<string>>();
        var entries = new List<ExpandedEntry>();
        foreach (var registration in _registry.Registrations)
        {
            var expanded = await registration.ExpandAsync(expansionScope.ServiceProvider, cancellationToken);
            known[registration] =
                new HashSet<string>(expanded.Select(static e => e.Route), StringComparer.OrdinalIgnoreCase);
            if (exportable.Contains(registration))
            {
                var fpMeta = registration.FingerprintMetadata;
                foreach (var entry in expanded)
                    entries.Add(new ExpandedEntry(entry, fpMeta));
            }
        }

        var excluded = _registry.ExcludedRegistrations();
        expansionScope.ServiceProvider.GetRequiredService<BevelExportState>().Activate(known, excluded);
        return new Expansion(known, excluded, entries);
    }

    /// <summary>
    ///     Resolves, de-duplicates and containment-checks every output path, in entry order, and allocates each page's
    ///     staging file. Pages, asset-folder files and static assets are all planned here, so every path error is reported
    ///     before any page renders.
    /// </summary>
    private OutputPlan PlanOutputs(ExportLocations locations, Expansion expansion, BevelExportStaging staging,
        CancellationToken cancellationToken)
    {
        var targetRoot = locations.TargetRoot;
        var writtenRelativePaths = new HashSet<string>(StringComparer.Ordinal);
        var foldedPaths = new Dictionary<string, (string Route, string Path)>(StringComparer.OrdinalIgnoreCase);
        var caseCollisions = new List<((string Route, string Path) First, (string Route, string Path) Second)>();
        var pages = new List<PageJob>(expansion.Entries.Count);

        foreach (var expanded in expansion.Entries)
        {
            var entry = expanded.Entry;
            cancellationToken.ThrowIfCancellationRequested();

            var relativePath = BevelOutputPathResolver.ResolveRelativeFilePath(entry.Route, _options.OutputStyle);
            EnsureNotReserved(relativePath, $"route '{entry.Route}'");
            if (!writtenRelativePaths.Add(relativePath))
                throw new InvalidOperationException(
                    $"Duplicate static output path '{relativePath}' produced for route '{entry.Route}'.");
            if (foldedPaths.TryGetValue(relativePath, out var firstEntry))
                caseCollisions.Add((firstEntry, (entry.Route, relativePath)));
            else
                foldedPaths[relativePath] = (entry.Route, relativePath);

            var fullPath =
                Path.GetFullPath(Path.Combine(targetRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
            BevelOutputSafety.EnsureContained(targetRoot, fullPath, entry.Route);

            pages.Add(new PageJob(entry, relativePath, fullPath, staging.NextFilePath(), expanded.Fingerprint));
        }

        var extras = new List<PlannedFile>();
        var assetOwners = new Dictionary<string, string>(StringComparer.Ordinal);
        PlanAssetFolders(locations, writtenRelativePaths, foldedPaths, caseCollisions, assetOwners, extras);
        PlanStaticAssets(locations, writtenRelativePaths, foldedPaths, caseCollisions, assetOwners, extras);
        if (locations.IsWebRoot && _options.Fingerprinting.Enabled)
            PlanInPlaceFingerprintAssets(locations, writtenRelativePaths, assetOwners, extras);
        return new OutputPlan(pages, extras, caseCollisions);
    }

    /// <summary>
    ///     Runs registered <see cref="IBevelAssetTransform" />s over copied assets (not contributed files) into staging
    ///     files, hashed from the staged bytes. Matching transforms chain in registration order. If assets fail, the
    ///     failure of the lowest-index asset is thrown.
    /// </summary>
    private async Task TransformAssetsAsync(OutputPlan plan, BevelExportStaging staging, int parallelism,
        CancellationToken cancellationToken)
    {
        if (_assetTransforms.Length == 0 || plan.Extras.Count == 0) return;

        var jobs = new List<(int Index, IBevelAssetTransform[] Transforms, string Staged)>();
        for (var i = 0; i < plan.Extras.Count; i++)
        {
            var file = plan.Extras[i];
            if (file.AssetSource is null || file.Contributed) continue;
            var matching = _assetTransforms.Where(t => t.CanTransform(file.Relative)).ToArray();
            if (matching.Length > 0) jobs.Add((i, matching, staging.NextFilePath()));
        }

        if (jobs.Count == 0) return;

        var failures = new Exception?[jobs.Count];
        var lowestFailure = int.MaxValue;

        async Task Run(int j, CancellationToken ct)
        {
            if (j > Volatile.Read(ref lowestFailure)) return;
            var (index, transforms, staged) = jobs[j];
            var file = plan.Extras[index];
            try
            {
                plan.Extras[index] = await TransformAssetAsync(file, transforms, staged, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                failures[j] = new InvalidOperationException(
                    $"Asset transform failed for '{file.Relative}': {ex.Message}", ex);
                int seen;
                while (j < (seen = Volatile.Read(ref lowestFailure)) &&
                       Interlocked.CompareExchange(ref lowestFailure, j, seen) != seen)
                {
                }
            }
        }

        if (parallelism <= 1 || jobs.Count <= 1)
        {
            for (var j = 0; j < jobs.Count; j++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Run(j, cancellationToken);
                if (failures[j] is not null) break;
            }
        }
        else
        {
            try
            {
                await Parallel.ForEachAsync(Enumerable.Range(0, jobs.Count),
                    new ParallelOptions { MaxDegreeOfParallelism = parallelism, CancellationToken = cancellationToken },
                    async (j, ct) => await Run(j, ct));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
        }

        for (var j = 0; j < failures.Length; j++)
            if (failures[j] is { } failure)
                ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static async Task<PlannedFile> TransformAssetAsync(PlannedFile file, IBevelAssetTransform[] transforms,
        string staged, CancellationToken cancellationToken)
    {
        await using var input = new FileStream(file.AssetSource!, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using var output = new FileStream(staged, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
            81920, FileOptions.Asynchronous);
        await using var body = new BevelHashingStream(output);

        Stream current = input;
        MemoryStream? intermediate = null;
        try
        {
            for (var i = 0; i < transforms.Length; i++)
            {
                var last = i == transforms.Length - 1;
                Stream destination = last ? body : new MemoryStream();
                await transforms[i].TransformAsync(current, destination, file.Relative, cancellationToken);
                if (last) break;
                var next = (MemoryStream)destination;
                next.Position = 0;
                intermediate?.Dispose();
                intermediate = next;
                current = next;
            }
        }
        finally
        {
            intermediate?.Dispose();
        }

        await body.FlushAsync(cancellationToken);
        var size = output.Length;
        string hash;
        if (body.IsReliable(size))
        {
            hash = body.GetHashHex();
        }
        else
        {
            output.Position = 0;
            hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(output, cancellationToken));
        }

        // AssetSource stays set: it still identifies the file as an asset (owner text, AssetsCopied). A non-null
        // StagedPath tells commit and byte counting to use the staged, transformed bytes.
        return file with { StagedPath = staged, Hash = hash, Size = size };
    }

    /// <summary>
    ///     Asset folders (<see cref="BevelOptions.AssetFolders" />): copied to <c>RequestPath/relative</c>. A path that
    ///     collides with a page or another asset fails the export, naming both.
    /// </summary>
    private void PlanAssetFolders(ExportLocations locations, HashSet<string> writtenRelativePaths,
        Dictionary<string, (string Route, string Path)> foldedPaths,
        List<((string Route, string Path) First, (string Route, string Path) Second)> caseCollisions,
        Dictionary<string, string> assetOwners, List<PlannedFile> extras)
    {
        var targetRoot = locations.TargetRoot;
        var excluded = BuildExcludeMatcher();
        foreach (var folder in BevelAssetFolders.Resolve(_options, locations.ContentRoot,
                     [locations.WebRoot, locations.AssetsSource]))
        {
            if (BevelOutputSafety.IsSameOrUnder(folder.Source, targetRoot) ||
                BevelOutputSafety.IsSameOrUnder(BevelOutputSafety.ResolvePhysical(folder.Source),
                    BevelOutputSafety.ResolvePhysical(targetRoot)))
                throw new InvalidOperationException(
                    $"Asset folder '{folder.Source}' contains the output directory '{targetRoot}'; choose a different OutputPath.");
            foreach (var (full, relative) in folder.Files(link =>
                         _logger.LogWarning(
                             "Asset folder '{Source}': skipped the symbolic link '{Link}' (links are never followed or exported).",
                             folder.Source, link)))
            {
                var rel = folder.OutputPath(relative);
                if (excluded?.Match(rel).HasMatches == true) continue;
                var owner = $"asset '{full}'";
                EnsureNotReserved(rel, owner);
                if (foldedPaths.TryGetValue(rel, out var existing) && writtenRelativePaths.Contains(rel))
                    throw new InvalidOperationException(
                        $"Output path '{rel}' is produced by both route '{existing.Route}' and {owner}. Rename the asset, move the folder's RequestPath, or exclude the route.");
                if (assetOwners.TryGetValue(rel, out var other))
                    throw new InvalidOperationException(
                        $"Output path '{rel}' is produced by both {other} and {owner}. Fix the overlapping AssetFolders.");
                assetOwners[rel] = owner;
                if (foldedPaths.TryGetValue(rel, out var folded))
                    caseCollisions.Add((folded, (owner, rel)));
                else
                    foldedPaths[rel] = (owner, rel);
                var dest = Path.GetFullPath(Path.Combine(targetRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
                BevelOutputSafety.EnsureContained(targetRoot, dest, rel);
                extras.Add(new PlannedFile(rel, rel, dest, null, full, null, null, 0));
            }
        }
    }

    /// <summary>
    ///     The exception to throw for a collision: the later-added file's callback result, else the earlier file's; core's
    ///     own exception when neither exists, returns null or throws.
    /// </summary>
    private static Exception Translate(BevelExportCollisionException collision,
        Func<BevelExportCollisionException, Exception?>? later, Func<BevelExportCollisionException, Exception?>? earlier)
    {
        var callback = later ?? earlier;
        if (callback is null) return collision;
        try
        {
            return callback(collision) ?? collision;
        }
        catch (Exception)
        {
            return collision;
        }
    }

    /// <summary>
    ///     Runs <see cref="IBevelExportFileContributor" />s (after rendering, before the lock) and appends their files to
    ///     <paramref name="planned" /> after the same path validation as pages and assets. Any collision fails the export
    ///     before anything is written.
    /// </summary>
    private async Task ContributeFilesAsync(ExportLocations locations, OutputPlan plan, PlannedFile[] pages,
        List<PlannedFile> planned, BevelExportStaging staging, Expansion expansion, CancellationToken cancellationToken)
    {
        await using var scope = _services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BevelExportState>().AttachRun(expansion.Run);
        var contributors = scope.ServiceProvider.GetServices<IBevelExportFileContributor>().ToList();
        if (contributors.Count == 0) return;

        var targetRoot = locations.TargetRoot;
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        var folded = new Dictionary<string, (string Route, string Path)>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in planned)
        {
            owners[f.Relative] = f.AssetSource is null ? $"route '{f.Route}'" : $"asset '{f.AssetSource}'";
            folded.TryAdd(f.Relative, (f.AssetSource is null ? f.Route : owners[f.Relative], f.Relative));
        }

        // Every directory implied by a planned path, with the first owner underneath it (file-vs-directory collisions).
        var dirOwners = new Dictionary<string, string>(StringComparer.Ordinal);
        // The callback is recorded in the same step that claims the directory (null for planned files and for contributed
        // files without a callback), so an owner and its callback can never come from different files.
        var dirCallbacks = new Dictionary<string, Func<BevelExportCollisionException, Exception?>?>(StringComparer.Ordinal);
        void AddDirs(string path, string owner, Func<BevelExportCollisionException, Exception?>? callback = null)
        {
            for (var i = path.IndexOf('/'); i >= 0; i = path.IndexOf('/', i + 1))
                if (dirOwners.TryAdd(path[..i], owner))
                    dirCallbacks[path[..i]] = callback;
        }

        foreach (var (path, owner) in owners) AddDirs(path, owner);
        // Collision callbacks of contributed files by output path (planned files have none). A path is claimed once.
        var pathCallbacks = new Dictionary<string, Func<BevelExportCollisionException, Exception?>?>(StringComparer.Ordinal);
        var snapshots = new List<(BevelContributedFile File, string Rel, string Source, string Owner, string Dest)>();

        var routes = pages.Select(static p => p.Route).ToList();
        var context = new BevelExportContributionContext(_options.PathBase, routes, scope.ServiceProvider);
        foreach (var contributor in contributors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            context.CurrentOwner = $"export file contributor {contributor.GetType().Name}";
            await contributor.ContributeAsync(context, cancellationToken);
        }

        foreach (var file in context.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rel = file.RelativePath.Replace('\\', '/');
            if (rel.StartsWith('/') || rel.Split('/').Any(static s => s.Length == 0 || s == "." || s == ".."))
                throw new InvalidOperationException(
                    $"{file.Owner} added the invalid output path '{file.RelativePath}': it must be relative to the output directory, use '/' separators and not contain empty, '.' or '..' segments.");
            var first = rel.Split('/')[0];
            if (first.Equals(BevelOutputManifest.FileName, StringComparison.OrdinalIgnoreCase) ||
                first.Equals(BevelOutputManifest.PendingFileName, StringComparison.OrdinalIgnoreCase) ||
                first.Equals(BevelOutputManifest.LockFileName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    $"{file.Owner} added '{file.RelativePath}', which is reserved: Bevel owns '{BevelOutputManifest.FileName}', '{BevelOutputManifest.PendingFileName}' and '{BevelOutputManifest.LockFileName}' in the output directory.");
            var source = Path.GetFullPath(file.SourcePath);
            if (!File.Exists(source))
                throw new InvalidOperationException(
                    $"{file.Owner} added '{rel}' from '{file.SourcePath}', which is not an existing file.");
            var owner = $"{file.Owner} (file '{source}')";
            if (owners.TryGetValue(rel, out var existing))
                throw Translate(new BevelExportCollisionException(rel, existing, owner), file.OnCollision,
                    pathCallbacks.GetValueOrDefault(rel));
            for (var i = rel.IndexOf('/'); i >= 0; i = rel.IndexOf('/', i + 1))
                if (owners.TryGetValue(rel[..i], out var fileOwner))
                    throw Translate(new BevelExportCollisionException(rel[..i], fileOwner, owner,
                        $"Output path '{rel[..i]}' is a file produced by {fileOwner}, but {owner} needs it as a directory (to write '{rel}'). Rename one of them, or change the contributor's output path."),
                        file.OnCollision, pathCallbacks.GetValueOrDefault(rel[..i]));
            if (dirOwners.TryGetValue(rel, out var dirOwner))
                throw Translate(new BevelExportCollisionException(rel, dirOwner, owner,
                    $"Output path '{rel}' is a file produced by {owner}, but it is also a directory because {dirOwner} writes beneath it. Rename one of them, or change the contributor's output path."),
                    file.OnCollision, dirCallbacks.GetValueOrDefault(rel));
            owners[rel] = owner;
            pathCallbacks[rel] = file.OnCollision;
            AddDirs(rel, owner, file.OnCollision);
            if (folded.TryGetValue(rel, out var other))
                plan.CaseCollisions.Add((other, (owner, rel)));
            else
                folded[rel] = (owner, rel);
            var dest = Path.GetFullPath(Path.Combine(targetRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
            BevelOutputSafety.EnsureContained(targetRoot, dest, rel);
            snapshots.Add((file, rel, source, owner, dest));
        }

        // Snapshot every source into staging once, hashing the bytes as they are copied: the hash recorded and the bytes
        // committed are the same bytes, even if a source changes (or is replaced) afterwards.
        foreach (var (file, rel, source, owner, dest) in snapshots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var staged = staging.NextFilePath();
            string hash;
            long size;
            try
            {
                await using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
                    FileOptions.Asynchronous | FileOptions.SequentialScan);
                await using var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    81920, FileOptions.Asynchronous);
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[81920];
                int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    sha.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }

                size = output.Length;
                hash = Convert.ToHexStringLower(sha.GetHashAndReset());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException($"{owner} could not be read: {ex.Message}", ex);
            }

            planned.Add(new PlannedFile(rel, rel, dest, staged, source,
                file.ContentType is null ? null : new BevelOutputManifest.FileMeta(200, file.ContentType), hash, size,
                true));
        }
    }

    /// <summary>
    ///     Static assets are copied only when exporting somewhere other than the web root (where they already live).
    /// </summary>
    private void PlanStaticAssets(ExportLocations locations, HashSet<string> writtenRelativePaths,
        Dictionary<string, (string Route, string Path)> foldedPaths,
        List<((string Route, string Path) First, (string Route, string Path) Second)> caseCollisions,
        Dictionary<string, string> assetOwners, List<PlannedFile> extras)
    {
        var targetRoot = locations.TargetRoot;
        var assetsSource = locations.AssetsSource;
        if (!_options.CopyStaticAssets || locations.IsWebRoot || assetsSource is null ||
            !Directory.Exists(assetsSource) || BevelOutputSafety.IsSameOrUnder(assetsSource, targetRoot)) return;

        // Files a previous export into the web root wrote (listed in its manifest) are earlier output, not assets:
        // copying them would resurrect stale pages (e.g. drafts exported by an earlier Debug run, with unrewritten links).
        HashSet<string> previousOutput;
        try
        {
            previousOutput = new HashSet<string>(BevelOutputManifest.Load(assetsSource).Keys, StringComparer.Ordinal);
        }
        catch (InvalidOperationException)
        {
            previousOutput = [];
        }

        var excluded = BuildExcludeMatcher();
        foreach (var file in Directory.GetFiles(assetsSource, "*", SearchOption.AllDirectories)
                     .OrderBy(static f => f, StringComparer.Ordinal))
        {
            var rel = Path.GetRelativePath(assetsSource, file).Replace('\\', '/');
            if (writtenRelativePaths.Contains(rel) || previousOutput.Contains(rel) ||
                IsReservedOutputPath(rel)) continue; // Bevel's own metadata is never an asset
            if (excluded?.Match(rel).HasMatches == true) continue;
            if (assetOwners.TryGetValue(rel, out var assetOwner))
                throw new InvalidOperationException(
                    $"Output path '{rel}' is produced by both the static assets directory file '{file}' and {assetOwner}. Rename one of them.");
            var assetName = $"asset '{file}'";
            if (foldedPaths.TryGetValue(rel, out var foldedOwner))
                caseCollisions.Add((foldedOwner, (assetName, rel)));
            else
                foldedPaths[rel] = (assetName, rel);
            var dest = Path.GetFullPath(Path.Combine(targetRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
            BevelOutputSafety.EnsureContained(targetRoot, dest, rel);
            extras.Add(new PlannedFile(rel, rel, dest, null, file, null, null, 0));
        }
    }

    /// <summary>
    ///     For in-place <c>wwwroot</c> exports with fingerprinting enabled, schedules fingerprinted copies of hand-written
    ///     matching files without claiming or modifying the source paths. Files already owned by the previous manifest or
    ///     pending journal are skipped so repeated exports never double-hash prior output.
    /// </summary>
    private void PlanInPlaceFingerprintAssets(ExportLocations locations, HashSet<string> writtenRelativePaths,
        Dictionary<string, string> assetOwners, List<PlannedFile> extras)
    {
        if (!Directory.Exists(locations.WebRoot)) return;

        var previous = BevelOutputManifest.Load(locations.TargetRoot);
        var pending = BevelOutputManifest.LoadPending(locations.TargetRoot);
        var ownedByPrevious = new HashSet<string>(previous.Keys, StringComparer.Ordinal);
        ownedByPrevious.UnionWith(pending.Keys);

        var excluded = BuildExcludeMatcher();
        var fpMatcher = BevelAssetFingerprinter.CreateMatcher(_options.Fingerprinting);
        var files = new List<(string Full, string Rel)>();
        WalkWebRootNoLinks(locations.WebRoot, "", files);
        files.Sort(static (a, b) => StringComparer.Ordinal.Compare(a.Rel, b.Rel));

        foreach (var (full, rel) in files)
        {
            if (writtenRelativePaths.Contains(rel) || assetOwners.ContainsKey(rel) ||
                ownedByPrevious.Contains(rel) || IsReservedOutputPath(rel)) continue;
            if (excluded?.Match(rel).HasMatches == true) continue;
            if (!fpMatcher.Match(rel).HasMatches) continue;
            var dest = Path.GetFullPath(Path.Combine(locations.TargetRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
            BevelOutputSafety.EnsureContained(locations.TargetRoot, dest, rel);
            extras.Add(new PlannedFile(rel, rel, dest, null, full, null, null, 0,
                Contributed: false, InPlaceFingerprintOnly: true));
        }
    }

    private void WalkWebRootNoLinks(string dir, string prefix, List<(string Full, string Rel)> files)
    {
        foreach (var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos())
        {
            if (entry.LinkTarget is not null || entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                _logger.LogWarning(
                    "Static assets directory '{WebRoot}': skipped the symbolic link '{Link}' (links are never followed or fingerprinted).",
                    dir, entry.FullName);
                continue;
            }

            if (entry is DirectoryInfo) WalkWebRootNoLinks(entry.FullName, prefix + entry.Name + "/", files);
            else files.Add((entry.FullName, prefix + entry.Name));
        }
    }

    private static bool ShouldFingerprintRoute(BevelFingerprintAssetMetadata? meta, string relative,
        Matcher fpMatcher, Matcher? fpExcludeMatcher)
    {
        if (meta is null) return false;
        return meta.RespectInclude
            ? fpMatcher.Match(relative).HasMatches
            : fpExcludeMatcher?.Match(relative).HasMatches != true;
    }

    /// <summary>
    ///     Three-pass asset fingerprinting: (1) hash non-CSS assets, (2) rewrite local <c>url(...)</c> references inside
    ///     CSS using Pass 1's map, (3) hash post-rewrite CSS so font/image updates cascade into stylesheet hashes.
    /// </summary>
    private async Task<(IReadOnlyDictionary<string, string>? Fingerprints, PlannedFile[] AssetRoutes)>
        FingerprintAssetsAsync(ExportLocations locations, OutputPlan plan, List<PageJob> remainingPageJobs,
            PlannedFile[] renderedAssetRoutes, Matcher fpMatcher, BevelExportStaging staging,
            CancellationToken cancellationToken)
    {
        var fp = _options.Fingerprinting;
        var targetRoot = locations.TargetRoot;
        var fingerprints = new Dictionary<string, string>(StringComparer.Ordinal);
        var additionalExtras = new List<PlannedFile>();
        var additionalRoutes = new List<PlannedFile>();

        var matchedExtraIndices = new List<int>();
        for (var i = 0; i < plan.Extras.Count; i++)
        {
            var file = plan.Extras[i];
            if (!file.Contributed && (file.InPlaceFingerprintOnly || fpMatcher.Match(file.Relative).HasMatches))
                matchedExtraIndices.Add(i);
        }

        static bool IsCss(PlannedFile f) => f.Relative.EndsWith(".css", StringComparison.OrdinalIgnoreCase);

        PlannedFile ApplyFingerprint(PlannedFile file, string hash, List<PlannedFile> keepList)
        {
            var newRel = BevelAssetFingerprinter.FormatFingerprintedPath(file.Relative, hash, fp.HashLength);
            var newFull = Path.GetFullPath(Path.Combine(targetRoot, newRel.Replace('/', Path.DirectorySeparatorChar)));
            fingerprints["/" + file.Relative] = "/" + newRel;

            if (fp.KeepUnfingerprinted && !file.InPlaceFingerprintOnly)
            {
                string? keepStaged = null;
                if (file.StagedPath is not null)
                {
                    keepStaged = staging.NextFilePath();
                    File.Copy(file.StagedPath, keepStaged, overwrite: false);
                }

                keepList.Add(file with { StagedPath = keepStaged, Hash = hash });
            }

            return file with
            {
                Relative = newRel,
                FullPath = newFull,
                Hash = hash,
                Route = file.AssetSource is null ? "/" + newRel : newRel
            };
        }

        // Pass 1: non-CSS assets.
        foreach (var i in matchedExtraIndices)
        {
            var file = plan.Extras[i];
            if (IsCss(file)) continue;
            cancellationToken.ThrowIfCancellationRequested();
            var hash = file.Hash ?? BevelOutputManifest.HashFile(file.StagedPath ?? file.AssetSource!);
            plan.Extras[i] = ApplyFingerprint(file, hash, additionalExtras);
        }

        for (var i = 0; i < renderedAssetRoutes.Length; i++)
        {
            var file = renderedAssetRoutes[i];
            if (IsCss(file)) continue;
            cancellationToken.ThrowIfCancellationRequested();
            var hash = file.Hash ?? BevelOutputManifest.HashFile(file.StagedPath ?? file.AssetSource!);
            renderedAssetRoutes[i] = ApplyFingerprint(file, hash, additionalRoutes);
        }

        // Pass 2: CSS url(...) rewriting using Pass 1's map.
        if (fp.RewriteCssUrls && fingerprints.Count > 0)
        {
            async Task<PlannedFile> RewriteCssAsync(PlannedFile file)
            {
                var sourcePath = file.StagedPath ?? file.AssetSource!;
                var css = await File.ReadAllTextAsync(sourcePath, Encoding.UTF8, cancellationToken);
                var rewritten = BevelAssetFingerprinter.RewriteCssUrls(css, file.Relative, fingerprints);
                if (ReferenceEquals(rewritten, css) || rewritten == css) return file;

                var bytes = new UTF8Encoding(false).GetBytes(rewritten);
                var newStaged = staging.NextFilePath();
                await File.WriteAllBytesAsync(newStaged, bytes, cancellationToken);
                return file with { StagedPath = newStaged, Hash = BevelOutputManifest.Hash(bytes), Size = bytes.Length };
            }

            foreach (var i in matchedExtraIndices)
            {
                var file = plan.Extras[i];
                if (!IsCss(file)) continue;
                cancellationToken.ThrowIfCancellationRequested();
                plan.Extras[i] = await RewriteCssAsync(file);
            }

            for (var i = 0; i < renderedAssetRoutes.Length; i++)
            {
                var file = renderedAssetRoutes[i];
                if (!IsCss(file)) continue;
                cancellationToken.ThrowIfCancellationRequested();
                renderedAssetRoutes[i] = await RewriteCssAsync(file);
            }
        }

        // Pass 3: CSS hashing (post-rewrite bytes).
        foreach (var i in matchedExtraIndices)
        {
            var file = plan.Extras[i];
            if (!IsCss(file)) continue;
            cancellationToken.ThrowIfCancellationRequested();
            var hash = file.Hash ?? BevelOutputManifest.HashFile(file.StagedPath ?? file.AssetSource!);
            plan.Extras[i] = ApplyFingerprint(file, hash, additionalExtras);
        }

        for (var i = 0; i < renderedAssetRoutes.Length; i++)
        {
            var file = renderedAssetRoutes[i];
            if (!IsCss(file)) continue;
            cancellationToken.ThrowIfCancellationRequested();
            var hash = file.Hash ?? BevelOutputManifest.HashFile(file.StagedPath ?? file.AssetSource!);
            renderedAssetRoutes[i] = ApplyFingerprint(file, hash, additionalRoutes);
        }

        if (additionalExtras.Count > 0) plan.Extras.AddRange(additionalExtras);
        if (additionalRoutes.Count > 0) renderedAssetRoutes = [.. renderedAssetRoutes, .. additionalRoutes];

        // Post-4c path, duplicate, and case-collision validation across all final paths.
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        var folded = new Dictionary<string, (string Route, string Path)>(StringComparer.OrdinalIgnoreCase);
        plan.CaseCollisions.Clear();

        void CheckPath(string rel, string full, string owner)
        {
            EnsureNotReserved(rel, owner);
            BevelOutputSafety.EnsureContained(targetRoot, full, owner);
            if (!seen.TryAdd(rel, owner))
                throw new InvalidOperationException(
                    $"Output path '{rel}' is produced by both {seen[rel]} and {owner}.");
            if (folded.TryGetValue(rel, out var existing))
                plan.CaseCollisions.Add((existing, (owner, rel)));
            else
                folded[rel] = (owner, rel);
        }

        foreach (var job in remainingPageJobs)
            CheckPath(job.Relative, job.FullPath, $"route '{job.Entry.Route}'");
        foreach (var file in renderedAssetRoutes)
            CheckPath(file.Relative, file.FullPath, DescribeOwner(file));
        foreach (var file in plan.Extras)
            CheckPath(file.Relative, file.FullPath, DescribeOwner(file));

        return (fingerprints.Count == 0 ? null : fingerprints, renderedAssetRoutes);
    }

    /// <summary>The matcher for <see cref="BevelOptions.ExcludeAssets" />, or null when none are configured.</summary>
    private Matcher? BuildExcludeMatcher()
    {
        if (_options.ExcludeAssets.Count == 0) return null;
        var matcher = new Matcher(StringComparison.OrdinalIgnoreCase);
        for (var i = 0; i < _options.ExcludeAssets.Count; i++)
        {
            var raw = _options.ExcludeAssets[i];
            var p = raw?.Trim().Replace('\\', '/');
            if (string.IsNullOrEmpty(p) || p.StartsWith('/') || p.Split('/').Any(static s => s == ".."))
                throw new InvalidOperationException(
                    $"BevelOptions.ExcludeAssets[{i}] ('{raw}') must be a non-empty glob relative to the output, without a leading '/' or '..'.");
            matcher.AddInclude(p.Contains('/') ? p : "**/" + p);
        }

        return matcher;
    }

    /// <summary>
    ///     Renders every page into its staging file, up to <paramref name="parallelism" /> at a time, and returns the
    ///     results in entry order. If pages fail, the failure of the lowest-index page is thrown (so the error does not
    ///     depend on timing) and pages after the first failure are not started. Cancellation propagates.
    /// </summary>
    private async Task<PlannedFile[]> RenderPagesAsync(IReadOnlyList<PageJob> pages, Expansion expansion,
        IReadOnlyDictionary<string, string>? fingerprints, int parallelism, CancellationToken cancellationToken)
    {
        var results = new PlannedFile[pages.Count];
        if (parallelism <= 1 || pages.Count <= 1)
        {
            for (var i = 0; i < pages.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                results[i] = await RenderPageAsync(pages[i], expansion, fingerprints, cancellationToken);
            }

            return results;
        }

        var lowestFailure = int.MaxValue;
        var failures = new Exception?[pages.Count];
        try
        {
            await Parallel.ForEachAsync(Enumerable.Range(0, pages.Count),
                new ParallelOptions { MaxDegreeOfParallelism = parallelism, CancellationToken = cancellationToken },
                async (index, ct) =>
                {
                    // Pages are handed out in index order, so every page below a failed one has already started.
                    if (index > Volatile.Read(ref lowestFailure)) return;
                    try
                    {
                        results[index] = await RenderPageAsync(pages[index], expansion, fingerprints, ct);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        failures[index] = ex;
                        int seen;
                        while (index < (seen = Volatile.Read(ref lowestFailure)) &&
                               Interlocked.CompareExchange(ref lowestFailure, index, seen) != seen)
                        {
                        }
                    }
                });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }

        for (var i = 0; i < failures.Length; i++)
            if (failures[i] is { } failure)
                ExceptionDispatchInfo.Capture(failure).Throw();

        return results;
    }

    /// <summary>
    ///     Renders one page in its own scope and request. The response is written to the page's staging file; its SHA-256
    ///     is computed while writing. Only thread-safe, read-only state is shared between pages.
    /// </summary>
    private async Task<PlannedFile> RenderPageAsync(PageJob job, Expansion expansion,
        IReadOnlyDictionary<string, string>? fingerprints, CancellationToken cancellationToken)
    {
        string hash;
        long size;
        BevelOutputManifest.FileMeta meta;
        await using (var scope = _services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<BevelExportState>()
                .Activate(expansion.Known, expansion.Excluded, expansion.Run, fingerprints);
            var httpContext = new DefaultHttpContext
            {
                RequestServices = scope.ServiceProvider,
                RequestAborted = cancellationToken
            };
            scope.ServiceProvider.GetRequiredService<BevelPageContext>().Set(job.Entry.Route, job.Entry.Item, null);
            httpContext.Request.Method = HttpMethods.Get;
            httpContext.Request.Path = job.Entry.Route;
            if (_options.PathBase.Length > 0) httpContext.Request.PathBase = _options.PathBase;
            await using var file = new FileStream(job.StagedPath, FileMode.CreateNew, FileAccess.ReadWrite,
                FileShare.None, 81920, FileOptions.Asynchronous);
            await using var body = new BevelHashingStream(file);
            httpContext.Response.Body = body;

            var result = await job.Entry.ExecuteAsync(scope.ServiceProvider, httpContext, cancellationToken);
            await result.ExecuteAsync(httpContext);
            await body.FlushAsync(cancellationToken);
            size = file.Length;
            if (body.IsReliable(size))
            {
                hash = body.GetHashHex();
            }
            else
            {
                // Something wrote around the stream (or seeked): the running hash is not the file's. Hash the file.
                file.Position = 0;
                hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancellationToken));
            }

            meta = new BevelOutputManifest.FileMeta(httpContext.Response.StatusCode, httpContext.Response.ContentType);
        }

        return new PlannedFile(job.Entry.Route, job.Relative, job.FullPath, job.StagedPath, null, meta, hash, size);
    }

    /// <summary>True when the first segment of an output path is one of Bevel's own metadata files (any case).</summary>
    internal static bool IsReservedOutputPath(string relative)
    {
        var first = relative.Split('/')[0];
        return first.Equals(BevelOutputManifest.FileName, StringComparison.OrdinalIgnoreCase) ||
               first.Equals(BevelOutputManifest.PendingFileName, StringComparison.OrdinalIgnoreCase) ||
               first.Equals(BevelOutputManifest.LockFileName, StringComparison.OrdinalIgnoreCase);
    }

    private static void EnsureNotReserved(string relative, string owner)
    {
        if (IsReservedOutputPath(relative))
            throw new InvalidOperationException(
                $"{owner} produces '{relative}', which is reserved: Bevel owns '{BevelOutputManifest.FileName}', '{BevelOutputManifest.PendingFileName}' and '{BevelOutputManifest.LockFileName}' in the output directory.");
    }

    private static string DescribeOwner(PlannedFile f) =>
        f.Contributed ? $"contributed file '{f.Relative}' (source '{f.AssetSource}')"
        : f.AssetSource is not null ? $"asset '{f.AssetSource}'"
        : $"route '{f.Route}'";

    /// <summary>
    ///     Fails when one planned output is a file and another is beneath it as a directory (exact, ordinal match):
    ///     the first conflict in plan order is thrown. Returns the conflicts that exist only when names are compared
    ///     ignoring case; they matter on case-insensitive volumes (see <see cref="ReportCasePrefixConflicts" />).
    /// </summary>
    private static List<(string File, string FileOwner, string Child, string ChildOwner)> FindPrefixConflicts(
        List<PlannedFile> planned)
    {
        var files = new Dictionary<string, PlannedFile>(StringComparer.Ordinal);
        foreach (var f in planned) files.TryAdd(f.Relative, f);
        var folded = planned.ToLookup(static f => f.Relative, StringComparer.OrdinalIgnoreCase);

        var foldedOnly = new List<(string, string, string, string)>();
        foreach (var f in planned)
            for (var i = f.Relative.IndexOf('/'); i >= 0; i = f.Relative.IndexOf('/', i + 1))
            {
                var prefix = f.Relative[..i];
                if (files.TryGetValue(prefix, out var parent))
                    throw new BevelExportCollisionException(prefix, DescribeOwner(parent), DescribeOwner(f),
                        $"Output path '{prefix}' is a file produced by {DescribeOwner(parent)}, but {DescribeOwner(f)} needs it as a directory (to write '{f.Relative}'). Rename one of them, or exclude the route or asset.");
                foreach (var other in folded[prefix])
                    foldedOnly.Add((other.Relative, DescribeOwner(other), f.Relative, DescribeOwner(f)));
            }

        return foldedOnly;
    }

    /// <summary>
    ///     A file and a directory whose names differ only by case (<c>A</c> and <c>a/b</c>) cannot coexist on a
    ///     case-insensitive volume: fails there (probing the real output directory, like
    ///     <see cref="ReportCaseCollisions" />), warns where both can exist.
    /// </summary>
    private void ReportCasePrefixConflicts(string targetRoot,
        List<(string File, string FileOwner, string Child, string ChildOwner)> conflicts)
    {
        if (conflicts.Count == 0) return;
        var lines = conflicts.Select(static c =>
            $"file '{c.File}' ({c.FileOwner}) and '{c.Child}' ({c.ChildOwner})").ToList();
        if (!IsCaseSensitiveDirectory(targetRoot))
            throw new InvalidOperationException(
                $"A static output file and a directory differ only by case, and '{targetRoot}' is on a case-insensitive file system, so they cannot both exist: " +
                string.Join("; ", lines) + ". Rename one of them.");
        foreach (var line in lines)
            _logger.LogWarning(
                "A static output file and a directory differ only by case: {Conflict}. Both are written here, but they cannot coexist on case-insensitive hosts (Windows, macOS by default).",
                line);
    }

    /// <summary>
    ///     Routes whose output paths differ only by case overwrite each other on a case-insensitive file system. Probes the
    ///     real output directory (once per export). Fails before anything is written, or warns when both can coexist here.
    /// </summary>
    private void ReportCaseCollisions(string targetRoot,
        List<((string Route, string Path) First, (string Route, string Path) Second)> caseCollisions)
    {
        if (caseCollisions.Count == 0) return;
        var sensitive = IsCaseSensitiveDirectory(targetRoot);
        var lines = caseCollisions.Select(static c =>
            $"route '{c.First.Route}' -> '{c.First.Path}' and route '{c.Second.Route}' -> '{c.Second.Path}'").ToList();
        if (!sensitive)
            throw new InvalidOperationException(
                $"Static output paths differ only by case, and '{targetRoot}' is on a case-insensitive file system, so one file would overwrite the other: " +
                string.Join("; ", lines) +
                ". Rename a route or make the values unique (for example [Unique(IgnoreCase = true)]).");
        foreach (var line in lines)
            _logger.LogWarning(
                "Static output paths differ only by case: {Collision}. Both files are written here, but they will collide on case-insensitive hosts (Windows, macOS by default).",
                line);
    }

    /// <summary>
    ///     Compares every planned file with what is on disk and with the previous manifest; throws one error when files
    ///     would be overwritten that Bevel did not write or that were modified since. Returns the hash every planned file
    ///     will have. Existing files are hashed at most once (see <see cref="ExistingFileHashes" />).
    /// </summary>
    private Dictionary<string, string> VerifyAgainstPreviousExport(string targetRoot, List<PlannedFile> planned,
        Dictionary<string, string> previous, Dictionary<string, HashSet<string>> pending, ExistingFileHashes hashes)
    {
        bool Ours(string rel, string hash) =>
            (previous.TryGetValue(rel, out var rec) && rec == hash) ||
            (pending.TryGetValue(rel, out var set) && set.Contains(hash));

        var conflicts = new List<string>();
        var modified = new List<string>();
        var plannedPaths = new HashSet<string>(planned.Select(static f => f.Relative), StringComparer.Ordinal);
        var desiredHashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in planned)
        {
            BevelOutputSafety.EnsureNoLinks(targetRoot, file.FullPath, file.Route);
            desiredHashes[file.Relative] = file.Hash ?? BevelOutputManifest.HashFile(file.AssetSource!);

            if (Directory.Exists(file.FullPath))
            {
                conflicts.Add($"{file.Relative} (is a directory)");
                continue;
            }

            if (!File.Exists(file.FullPath)) continue;

            var currentHash = hashes.Get(file.FullPath);
            if (currentHash ==
                desiredHashes
                    [file.Relative]) continue; // already exactly what we would write (adopted if it was not ours)

            if (Ours(file.Relative, currentHash)) continue;
            if (previous.ContainsKey(file.Relative))
            {
                modified.Add(file.Relative);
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
                if (!plannedPaths.Contains(rel) && File.Exists(full) && !Ours(rel, hashes.Get(full)))
                    modified.Add(rel + " (no longer produced; would be deleted)");
            }

        if (_options.CleanOutputDirectory)
            foreach (var rel in pending.Keys)
            {
                // Files only an interrupted export wrote (not in the manifest) that are not produced now: ours only when unchanged.
                if (previous.ContainsKey(rel) || plannedPaths.Contains(rel)) continue;
                var full = Path.GetFullPath(Path.Combine(targetRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
                if (!BevelOutputSafety.PassesThroughLink(targetRoot, full) && File.Exists(full) &&
                    !Ours(rel, hashes.Get(full)))
                    modified.Add(rel + " (left by an interrupted export; no longer produced)");
            }

        if (conflicts.Count == 0 && modified.Count == 0) return desiredHashes;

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

    /// <summary>Writes every planned file that differs from what is on disk (staged files are renamed into place).</summary>
    private static CommitResult CommitFiles(string targetRoot, List<PlannedFile> planned, int pageCount,
        Dictionary<string, string> desiredHashes, ExistingFileHashes hashes, Action<string, int>? failurePoint = null)
    {
        var manifest = new Dictionary<string, string>(StringComparer.Ordinal);
        var manifestMeta = new Dictionary<string, BevelOutputManifest.FileMeta>(StringComparer.Ordinal);
        var exportedFiles = new List<BevelExportedFile>(pageCount);
        var assetsCopied = 0;
        int written = 0, unchanged = 0;
        long bytes = 0;
        var index = 0;
        foreach (var file in planned)
        {
            BevelOutputSafety.EnsureNoLinks(targetRoot, file.FullPath, file.Route);
            Directory.CreateDirectory(Path.GetDirectoryName(file.FullPath)!);
            BevelOutputSafety.EnsureNoLinks(targetRoot, file.FullPath, file.Route);

            var same = File.Exists(file.FullPath) && hashes.Get(file.FullPath) == desiredHashes[file.Relative];
            if (same) unchanged++;
            else written++;
            bytes += file.StagedPath is null ? new FileInfo(file.AssetSource!).Length : file.Size;
            if (file.AssetSource is not null)
            {
                if (!same)
                {
                    if (file.StagedPath is not null) File.Move(file.StagedPath, file.FullPath, true);
                    else BevelOutputManifest.CopyAtomic(file.AssetSource, file.FullPath);
                }

                assetsCopied++;
                manifest[file.Relative] = desiredHashes[file.Relative];
                if (file.Meta is not null) manifestMeta[file.Relative] = file.Meta;
                failurePoint?.Invoke("file-committed", index++);
                continue;
            }

            // Staging and the output directory are on the same volume, so this is a rename that replaces the target.
            if (!same) File.Move(file.StagedPath!, file.FullPath, true);
            manifest[file.Relative] = desiredHashes[file.Relative];
            if (file.Meta is not null) manifestMeta[file.Relative] = file.Meta;
            exportedFiles.Add(new BevelExportedFile(file.Route, file.Relative, file.FullPath, file.Size,
                file.Meta?.ContentType));
            failurePoint?.Invoke("file-committed", index++);
        }

        return new CommitResult(manifest, manifestMeta, exportedFiles, assetsCopied, written, unchanged, bytes);
    }

    /// <summary>
    ///     Removes files Bevel wrote last time but did not produce now (only those, verified unmodified), then empty
    ///     directories. Returns how many files were deleted. When cleaning is off, they stay owned by the manifest.
    /// </summary>
    private int RemoveStaleFiles(string targetRoot, Dictionary<string, string> previous,
        Dictionary<string, HashSet<string>> pending, Dictionary<string, string> manifest)
    {
        var deleted = 0;
        // Files only an interrupted export wrote are deleted too (verified earlier); never kept when cleaning is off.
        if (_options.CleanOutputDirectory)
            foreach (var rel in pending.Keys)
            {
                if (previous.ContainsKey(rel) || manifest.ContainsKey(rel)) continue;
                var full = Path.GetFullPath(Path.Combine(targetRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
                if (File.Exists(full)) deleted++;
                BevelOutputManifest.DeleteStale(targetRoot, rel);
            }

        foreach (var (rel, hash) in previous)
        {
            if (manifest.ContainsKey(rel)) continue;
            if (!_options.CleanOutputDirectory)
            {
                manifest[rel] = hash; // keep owning it without deleting
                continue;
            }

            if (File.Exists(Path.GetFullPath(Path.Combine(targetRoot, rel.Replace('/', Path.DirectorySeparatorChar)))))
                deleted++;
            BevelOutputManifest.DeleteStale(targetRoot, rel);
        }

        return deleted;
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

    private sealed record ExportLocations(
        string ContentRoot,
        string WebRoot,
        string TargetRoot,
        string? AssetsSource,
        bool IsWebRoot,
        string TargetPhysical);

    private sealed record ExpandedEntry(BevelStaticRouteEntry Entry, BevelFingerprintAssetMetadata? Fingerprint);

    /// <summary>
    ///     What the mappings expanded to. <see cref="Known" /> and <see cref="Excluded" /> are never modified after
    ///     expansion; every page's scope reads them concurrently.
    /// </summary>
    private sealed record Expansion(
        IReadOnlyDictionary<BevelEndpointRegistration, HashSet<string>> Known,
        IReadOnlySet<BevelEndpointRegistration> Excluded,
        List<ExpandedEntry> Entries)
    {
        /// <summary>Identity token of this export run (see <see cref="BevelExportState.Run" />); small and unrelated to the route data.</summary>
        public object Run { get; } = new();
    }

    private sealed record PageJob(BevelStaticRouteEntry Entry, string Relative, string FullPath, string StagedPath,
        BevelFingerprintAssetMetadata? Fingerprint = null);

    private sealed record OutputPlan(
        List<PageJob> Pages,
        List<PlannedFile> Extras,
        List<((string Route, string Path) First, (string Route, string Path) Second)> CaseCollisions);

    private sealed record CommitResult(
        Dictionary<string, string> Manifest,
        Dictionary<string, BevelOutputManifest.FileMeta> ManifestMeta,
        List<BevelExportedFile> Files,
        int AssetsCopied,
        int Written,
        int Unchanged,
        long Bytes);

    /// <summary>The hash of each existing target file, computed on first use and reused by every later phase.</summary>
    private sealed class ExistingFileHashes
    {
        private readonly Dictionary<string, string> _hashes = new(StringComparer.Ordinal);

        public string Get(string fullPath)
        {
            if (!_hashes.TryGetValue(fullPath, out var hash))
                _hashes[fullPath] = hash = BevelOutputManifest.HashFile(fullPath);
            return hash;
        }
    }

    private sealed record PlannedFile(
        string Route,
        string Relative,
        string FullPath,
        string? StagedPath,
        string? AssetSource,
        BevelOutputManifest.FileMeta? Meta,
        string? Hash,
        long Size,
        bool Contributed = false,
        bool InPlaceFingerprintOnly = false);
}
