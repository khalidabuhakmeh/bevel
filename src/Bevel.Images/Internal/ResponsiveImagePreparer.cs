using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bevel.Images.Internal;

/// <summary>What to do when the source URL cannot be resolved to a file Bevel serves (BEVEL131).</summary>
internal enum UnresolvedPolicy
{
    /// <summary>Fail the export (BEVEL131 error); warn and render a plain image in dev. Used by <c>&lt;BevelImage&gt;</c>.</summary>
    ThrowOnExport,

    /// <summary>Always log BEVEL131 as a warning and return no variants. Used for images found in content.</summary>
    Warn,
}

/// <summary>One image to prepare. Null optional values fall back to defaults and matching rules.</summary>
internal sealed record PrepareRequest(
    string Src,
    IReadOnlyList<int>? Widths = null,
    int? Quality = null,
    bool? Lossless = null,
    string? SizesOverride = null,
    bool Markdown = false,
    UnresolvedPolicy Unresolved = UnresolvedPolicy.ThrowOnExport,
    bool? Avif = null,
    int? AvifQuality = null);

/// <summary>One kept variant as it appears in <c>srcset</c>.</summary>
internal sealed record PreparedVariant(string Url, int Width);

/// <summary>
///     The outcome for one image. With no <see cref="Variants" /> the caller renders a plain image from
///     <see cref="FallbackSrc" /> (and <see cref="Width" />/<see cref="Height" /> when known).
/// </summary>
internal sealed record PreparedImage(
    string FallbackSrc,
    int? Width,
    int? Height,
    IReadOnlyList<PreparedVariant> Variants,
    string SrcSet,
    string Sizes)
{
    public IReadOnlyList<PreparedVariant> AvifVariants { get; init; } = [];

    public string AvifSrcSet { get; init; } = "";
}

/// <summary>
///     The one place that turns an image URL into responsive variants: resolve, apply settings, probe, encode every
///     kept width through the cache, and only then record (export) or register (dev) exactly the variants it returns.
///     Scoped, because the export run comes from the scoped <see cref="BevelExportState" />; it holds no process-wide
///     mutable state of its own. Within one scope (one page render) work is memoized on two levels:
///     <list type="bullet">
///         <item>
///             <b>Per file</b> (resolved physical path, widths, quality, lossless, policy): the probe and the per-width cache
///             results. Any number of URLs, URL spellings or asset-folder prefixes that reach one file cost one probe and one
///             set of cache calls.
///         </item>
///         <item>
///             <b>Per site path</b> (the file key plus the canonical site path): the fallback URL, the variant paths, the
///             <c>srcset</c>, the recording (export) or registration (dev) and its warnings. Each distinct URL gets its own
///             files and its own conflict check, so two prefixes for one file never share each other's URLs.
///         </item>
///     </list>
///     <c>sizes</c> is applied per request on top. The two policies are kept apart because they differ on failure (throw
///     versus warn). Shared work runs without any caller's cancellation token; each caller waits on it with its own.
/// </summary>
internal sealed class ResponsiveImagePreparer(
    IServiceProvider services,
    ImageSourceResolver resolver,
    ImageSettingsResolver settings,
    ImageVariantCache cache,
    IImageEncoder encoder,
    ImageRequirementCollector collector,
    DevVariantRegistry devRegistry,
    BevelExportState export,
    BevelExportProgress progress,
    Microsoft.Extensions.Options.IOptions<BevelOptions> bevelOptions,
    ILoggerFactory loggerFactory)
{
    // Same category the component logged under before the extraction.
    private readonly ILogger _logger = loggerFactory.CreateLogger<BevelImage>();

    // Resolved on first use (as the component's [Inject] did), so hosts that only serve dev variants need not register ISiteLinks.
    private ISiteLinks? _links;
    private ISiteLinks Links => _links ??= services.GetRequiredService<ISiteLinks>();

    /// <summary>Memo state sizes (tests only).</summary>
    internal int MemoCount
    {
        get
        {
            lock (_lock) return _files.Count + _sites.Count;
        }
    }

    internal int DirectoryListings => _identity.DirectoryListings;

    // The key's path is the file's canonical on-disk spelling, not the URL's (see SourceFileIdentity).
    private readonly record struct MemoKey(string PhysicalPath, string Widths, int Quality, bool Lossless, UnresolvedPolicy Policy, int AvifQuality);

    private readonly record struct SiteKey(MemoKey File, string DecodedPath);

    /// <summary>Everything that depends only on the file and the settings, never on the URL that reached it.</summary>
    private sealed record FileWork(int? Width, int? Height, IReadOnlyList<KeptVariant> Kept, long SourceBytes,
        IReadOnlyList<KeptVariant>? KeptAvif = null);

    private sealed record KeptVariant(VariantSpec Spec, string CachePath, string CacheKey, int Width);

    private readonly object _lock = new();
    private readonly SourceFileIdentity _identity = new();
    private readonly Dictionary<MemoKey, Lazy<Task<FileWork>>> _files = [];
    private readonly Dictionary<SiteKey, Lazy<Task<PreparedImage>>> _sites = [];
    private readonly Dictionary<string, Lazy<Task<(int Width, int Height)?>>> _dimensions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _warnedUnresolved = new(StringComparer.Ordinal);

    public async ValueTask<PreparedImage> PrepareAsync(PrepareRequest request, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        EnsureRecordable();
        var fallback = Links.Asset(request.Src);
        var exporting = export.Active;
        var result = resolver.TryResolve(request.Src, BevelPathBase.Effective(bevelOptions.Value.PathBase, export.Active,
            services.GetService<Microsoft.AspNetCore.Http.IHttpContextAccessor>()?.HttpContext));
        if (result.Source is not { } source)
        {
            if (request.Unresolved == UnresolvedPolicy.ThrowOnExport && exporting)
                throw new ImageDiagnosticException(Diagnostics.SourceUnresolved, result.Error!, formatted: true);
            // Once per scope per normalized path (query, fragment and PathBase variants of one missing file warn once).
            bool first;
            lock (_lock) first = _warnedUnresolved.Add(result.NormalizedPath ?? request.Src);
            if (first)
                _logger.LogWarning("{Message}", result.Error!.Replace("error BEVEL131", "warning BEVEL131", StringComparison.Ordinal));
            return Plain(fallback, null, null);
        }

        fallback = Links.Asset(source.SitePath);
        var s = settings.Resolve(source.SitePath, request.Markdown);
        if (s.Skip)
        {
            // A deliberately skipped image is served as-is, but still gets its intrinsic size when the header allows it.
            var skipDims = await DimensionsAsync(source, ct).ConfigureAwait(false);
            return Plain(fallback, skipDims?.Width, skipDims?.Height);
        }

        var widths = request.Widths is { Count: > 0 } w ? w.Distinct().Order().ToArray() : [.. s.Widths];
        if (widths.Any(static x => x <= 0)) throw new ImageDiagnosticException(Diagnostics.InvalidOptions, "BevelImage Widths must be positive.");
        if (request.Widths is not null && !ImageLimits.WidthsAreWithinLimits(widths, out var widthsWhy))
            throw new ImageDiagnosticException(Diagnostics.InvalidOptions, "BevelImage Widths " + widthsWhy);
        var quality = request.Quality ?? s.Quality;
        if (quality is < 1 or > 100) throw new ImageDiagnosticException(Diagnostics.InvalidOptions, $"BevelImage Quality must be 1-100, got {quality}.");
        var lossless = request.Lossless ?? s.Lossless;
        var avif = request.Avif ?? s.Avif;
        var avifQuality = request.AvifQuality ?? s.AvifQuality;
        if (avif && avifQuality is < 1 or > 100)
            throw new ImageDiagnosticException(Diagnostics.InvalidOptions, $"BevelImage AvifQuality must be 1-100, got {avifQuality}.");
        // 0 means "no AVIF" so that the memo is shared by every image that does not ask for it, whatever its quality setting.
        var avifKey = avif ? (lossless ? -1 : avifQuality) : 0;
        // The component passes its own (validated by the caller) parameter. For content (Markdown) the value may come from an
        // author's attribute: blank means "not set", anything else is returned unchanged and never causes a throw.
        var sizes = request.Markdown && string.IsNullOrWhiteSpace(request.SizesOverride)
            ? s.Sizes
            : request.SizesOverride ?? s.Sizes;

        var contentPolicy = request.Unresolved == UnresolvedPolicy.Warn;
        var fileKey = new MemoKey(_identity.Canonical(source.Root, source.PhysicalPath), string.Join(',', widths), quality, lossless, request.Unresolved, avifKey);
        var siteKey = new SiteKey(fileKey, source.DecodedPath);
        Lazy<Task<FileWork>> fileLazy;
        Lazy<Task<PreparedImage>> siteLazy;
        lock (_lock)
        {
            if (!_files.TryGetValue(fileKey, out fileLazy!))
            {
                // The shared work uses no caller's token: one caller cancelling must not fail another.
                fileLazy = Memoize(_files, fileKey, () => PrepareFileAsync(source, widths, quality, lossless, avif, avifQuality, contentPolicy, exporting));
            }

            if (!_sites.TryGetValue(siteKey, out siteLazy!))
            {
                var fl = fileLazy;
                siteLazy = Memoize(_sites, siteKey, () => FinishAsync(fl, source, fallback, contentPolicy, exporting));
            }
        }

        var siteTask = siteLazy.Value;
        try
        {
            var core = await siteTask.WaitAsync(ct).ConfigureAwait(false);
            return core with { Sizes = sizes };
        }
        catch
        {
            // A faulted preparation is not remembered (a later request tries again and throws or warns again). A caller that
            // merely stopped waiting (its own cancellation) leaves the shared work in place.
            lock (_lock)
            {
                if (siteTask.IsFaulted && _sites.TryGetValue(siteKey, out var cs) && ReferenceEquals(cs, siteLazy)) _sites.Remove(siteKey);
                if (fileLazy.IsValueCreated && fileLazy.Value.IsFaulted && _files.TryGetValue(fileKey, out var cf) && ReferenceEquals(cf, fileLazy))
                    _files.Remove(fileKey);
            }

            throw;
        }
    }

    /// <summary>
    ///     Creates the memo entry for <paramref name="key" />. A task that faults removes its own entry as soon as it completes
    ///     (even when every waiter has already stopped waiting), so the next request retries cleanly instead of receiving the
    ///     old fault. A caller that merely stops waiting does not remove anything.
    /// </summary>
    private Lazy<Task<T>> Memoize<TKey, T>(Dictionary<TKey, Lazy<Task<T>>> map, TKey key, Func<Task<T>> factory) where TKey : notnull
    {
        Lazy<Task<T>>? self = null;
        self = new Lazy<Task<T>>(() =>
        {
            var task = factory();
            task.ContinueWith(t =>
            {
                _ = t.Exception; // observed here
                lock (_lock)
                {
                    if (map.TryGetValue(key, out var current) && ReferenceEquals(current, self)) map.Remove(key);
                }
            }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return task;
        }, LazyThreadSafetyMode.ExecutionAndPublication);
        map[key] = self;
        return self;
    }

    /// <summary>
    ///     Intrinsic size of a source that is not processed (a skipped image), memoized per file identity for this scope.
    ///     Never warns: a header that cannot be read just means no dimensions.
    /// </summary>
    private async Task<(int Width, int Height)?> DimensionsAsync(ResolvedImageSource source, CancellationToken ct)
    {
        var key = _identity.Canonical(source.Root, source.PhysicalPath);
        Lazy<Task<(int Width, int Height)?>> lazy;
        lock (_lock)
        {
            if (!_dimensions.TryGetValue(key, out lazy!))
            {
                lazy = new Lazy<Task<(int Width, int Height)?>>(() => ReadDimensionsAsync(source), LazyThreadSafetyMode.ExecutionAndPublication);
                _dimensions[key] = lazy;
            }
        }

        return await lazy.Value.WaitAsync(ct).ConfigureAwait(false);
    }

    private async Task<(int Width, int Height)?> ReadDimensionsAsync(ResolvedImageSource source)
    {
        try
        {
            await using var stream = new FileStream(source.PhysicalPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true);
            var probe = await encoder.ProbeAsync(stream, source.PhysicalPath, CancellationToken.None).ConfigureAwait(false);
            if (probe.Width > 0 && probe.Height > 0) return (probe.Width, probe.Height);
            return probe.PassThrough == PassThroughReason.Svg ? SvgDimensions.TryRead(source.PhysicalPath) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The file-dependent work: probe and one cache call per candidate width. No URL, no recording.</summary>
    private async Task<FileWork> PrepareFileAsync(ResolvedImageSource source, int[] widths, int quality, bool lossless,
        bool avif, int avifQuality, bool contentPolicy, bool exporting)
    {
        ImageProbe probe;
        try
        {
            await using var stream = new FileStream(source.PhysicalPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true);
            probe = await encoder.ProbeAsync(stream, source.PhysicalPath, CancellationToken.None);
        }
        catch (Exception ex) when (contentPolicy && ex is IOException or UnauthorizedAccessException)
        {
            // Images found in content never fail an export: a file that cannot be read is served as-is.
            WarnServedAsIs(Diagnostics.EncodeFailed, source.SitePath, ex.Message);
            return new FileWork(null, null, [], 0);
        }

        if (probe.ShouldPassThrough)
        {
            if (probe.DiagnosticCode is { } code) WarnServedAsIs(code, source.SitePath, probe.Message);
            // Passthrough images keep their intrinsic size when it is known (raster header) or readable (SVG), so the
            // page does not shift as they load. Unknown stays null.
            var dims = probe.Width > 0 && probe.Height > 0
                ? (probe.Width, probe.Height)
                : probe.PassThrough == PassThroughReason.Svg ? SvgDimensions.TryRead(source.PhysicalPath) : null;
            return new FileWork(dims?.Item1, dims?.Item2, [], 0);
        }

        // Never upscale: keep configured widths below the source width, and add the source width itself.
        var candidates = widths.Where(x => x < probe.Width).Append(probe.Width).Distinct().Order().ToArray();
        var kept = new List<KeptVariant>();
        foreach (var width in candidates)
        {
            var spec = new VariantSpec(width, quality, lossless);
            ImageVariantResult r;
            try
            {
                r = await cache.GetOrCreateAsync(source.PhysicalPath, spec, CancellationToken.None);
            }
            catch (Exception ex) when (contentPolicy && ex is IOException or UnauthorizedAccessException)
            {
                WarnServedAsIs(Diagnostics.EncodeFailed, source.SitePath, ex.Message);
                return new FileWork(probe.Width, probe.Height, [], 0);
            }

            if (r.PassThrough is PassThroughReason.TooLarge or PassThroughReason.Unreadable)
            {
                // The probe passed but the encode stage could not use the source: the same BEVEL132/133 warning as the probe stage, once per image.
                var code = r.PassThrough == PassThroughReason.TooLarge ? Diagnostics.SourceTooLarge : Diagnostics.EncodeFailed;
                WarnServedAsIs(code, source.SitePath, r.Message);
                return new FileWork(probe.Width, probe.Height, [], 0); // all variants are dropped; the plain <img> keeps the intrinsic size
            }

            if (!r.Kept || r.Path is null || r.Key is null) continue;
            kept.Add(new KeptVariant(spec, r.Path, r.Key, r.Width > 0 ? r.Width : spec.Width));
        }

        // AVIF rides along with WebP: it is only offered for an image that has WebP variants (a <source> list needs the fallback),
        // never fails the image, and never records anything by itself. A failure drops the AVIF sources and keeps WebP.
        var keptAvif = new List<KeptVariant>();
        if (avif && kept.Count > 0)
        {
            foreach (var width in kept.Select(static k => k.Width).Distinct())
            {
                var spec = new VariantSpec(width, avifQuality, lossless, OutputFormat.Avif);
                ImageVariantResult r;
                try
                {
                    r = await cache.GetOrCreateAsync(source.PhysicalPath, spec, CancellationToken.None);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    WarnAvifSkipped(source.SitePath, ex.Message);
                    keptAvif.Clear();
                    break;
                }

                if (r.PassThrough is not PassThroughReason.None)
                {
                    WarnAvifSkipped(source.SitePath, r.Message);
                    keptAvif.Clear();
                    break;
                }

                if (!r.Kept || r.Path is null || r.Key is null) continue; // not smaller than the original: this width has no AVIF
                keptAvif.Add(new KeptVariant(spec, r.Path, r.Key, r.Width > 0 ? r.Width : spec.Width));
            }
        }

        // Every file-system access happens before anything is recorded or registered. For content a failure here (the
        // source vanished or became unreadable after the cache calls) means "served as-is", never a failed export.
        long sourceBytes = 0;
        if (kept.Count > 0 && exporting)
        {
            try
            {
                sourceBytes = new FileInfo(source.PhysicalPath).Length;
            }
            catch (Exception ex) when (contentPolicy && ex is IOException or UnauthorizedAccessException)
            {
                WarnServedAsIs(Diagnostics.EncodeFailed, source.SitePath, ex.Message);
                return new FileWork(null, null, [], 0);
            }
        }

        return new FileWork(probe.Width, probe.Height, kept, sourceBytes, keptAvif);
    }

    /// <summary>True when this scope is the request scope of a live HTTP request (not a captured or unrelated scope).</summary>
    private bool IsLiveRequestScope() =>
        services.GetService<Microsoft.AspNetCore.Http.IHttpContextAccessor>()?.HttpContext is { } http &&
        ReferenceEquals(http.RequestServices, services);

    /// <summary>
    ///     The scope contract. A scope that carries an export run records for that run. While a static export is running anywhere in the
    ///     process, any other scope throws, except the request scope of a live HTTP request, which registers dev variants as dev serving
    ///     does. With no export running, every non-run scope registers dev variants. An export-activated scope without a run always throws, and so does
    ///     the file-contributor scope (a run attached but not activated): it runs after rendering, so nothing it prepares could be exported.
    /// </summary>
    private void EnsureRecordable()
    {
        // The file-contributor phase has a run but is not an export render scope: the images contributor may already have collected
        // its snapshot (or run later and miss nothing it could not know about), so variants prepared here could not be guaranteed
        // to be written. Refuse rather than return a srcset whose files may never be exported.
        if (export is { Run: not null, Active: false })
            throw new InvalidOperationException(
                "Bevel.Images: images were prepared during the export's file-contributor phase (IBevelExportFileContributor), which runs " +
                "after pages are rendered, so the variants could not be exported. Prepare images while the page renders (a component or " +
                "page that injects IBevelImages / IBevelMarkdownRenderer), or add the files you need from the contributor yourself.");
        if (export.Run is null && (export.Active || (progress.InProgress && !IsLiveRequestScope())))
            throw new InvalidOperationException(
                "Bevel.Images: images were prepared from a scope that is not part of the running static export, so their variants would " +
                "never be exported. Resolve IBevelImages / IBevelMarkdownRenderer inside the export's render scope (inject it into a " +
                "component or page, or use the scope the exporter provides), not from the root provider, a singleton or an unrelated scope.");
    }

    /// <summary>
    ///     The URL-dependent part for one site path: variant paths, srcset, and the recording (export) or registration (dev).
    ///     Runs once per site path per scope, so its conflict check, its warnings and its records are per URL.
    /// </summary>
    private async Task<PreparedImage> FinishAsync(Lazy<Task<FileWork>> fileWork, ResolvedImageSource source, string fallback,
        bool contentPolicy, bool exporting)
    {
        var work = await fileWork.Value.ConfigureAwait(false);
        if (work.Kept.Count == 0) return Plain(fallback, work.Width, work.Height);

        var items = work.Kept.Select(k => (Rel: VariantPathBuilder.Build(source.DecodedPath, k.Width, k.CacheKey), Variant: k)).ToList();
        var avifItems = (work.KeptAvif ?? []).Select(k => (Rel: VariantPathBuilder.Build(source.DecodedPath, k.Width, k.CacheKey, OutputFormat.Avif), Variant: k)).ToList();
        items.AddRange(avifItems);
        if (exporting)
        {
            var run = export.Run ?? throw new InvalidOperationException(
                "Bevel.Images: <BevelImage> rendered in an export scope that has no export run (BevelExportState.Run is not set).");
            try
            {
                // All of this image's variants or none: a conflict never leaves a partial record behind.
                collector.RecordAll([.. items.Select(static i => (i.Rel, i.Variant.CachePath, i.Variant.CacheKey))], work.SourceBytes, run);
            }
            catch (ImageDiagnosticException ex) when (contentPolicy && ex.Code == Diagnostics.VariantConflict)
            {
                // Content can reach this (two served files whose names differ only by case): warn and keep the plain image.
                _logger.LogWarning(Diagnostics.EventFor(ex.Code), "{Message}", Diagnostics.FormatAs("warning", ex.Code, ex.Detail));
                return Plain(fallback, null, null);
            }
        }
        else
        {
            // The development registry cannot conflict: it is keyed by the exact variant path and a later registration of
            // the same path simply replaces an identical entry (the hash in the path covers source and settings).
            foreach (var (rel, v) in items) devRegistry.Register(rel, source.PhysicalPath, v.Spec, v.CacheKey, source.SitePath);
        }

        var variants = items.Take(work.Kept.Count).Select(i => new PreparedVariant(Links.Asset(VariantPathBuilder.ToUrl(i.Rel)), i.Variant.Width)).ToList();
        var avifVariants = avifItems.Select(i => new PreparedVariant(Links.Asset(VariantPathBuilder.ToUrl(i.Rel)), i.Variant.Width)).ToList();
        return new PreparedImage(fallback, work.Width, work.Height, variants, SrcSetOf(variants), "100vw")
        {
            AvifVariants = avifVariants,
            AvifSrcSet = SrcSetOf(avifVariants),
        };
    }

    private static string SrcSetOf(IEnumerable<PreparedVariant> variants) =>
        string.Join(", ", variants.Select(v => string.Create(CultureInfo.InvariantCulture, $"{v.Url} {v.Width}w")));

    private void WarnAvifSkipped(string sitePath, string? message) =>
        _logger.LogWarning(Diagnostics.EventFor(Diagnostics.EncodeFailed), "{Message}",
            Diagnostics.FormatAs("warning", Diagnostics.EncodeFailed, $"AVIF variants of '{sitePath}' were skipped; WebP is used. {message}"));

    private void WarnServedAsIs(string code, string sitePath, string? message) =>
        _logger.LogWarning(Diagnostics.EventFor(code), "{Message}",
            Diagnostics.FormatAs("warning", code, $"'{sitePath}' is served as-is. {message}"));

    private static PreparedImage Plain(string fallback, int? width, int? height) =>
        new(fallback, width, height, [], "", "100vw");
}
