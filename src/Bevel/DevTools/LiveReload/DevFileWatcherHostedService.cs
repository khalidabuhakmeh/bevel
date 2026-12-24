using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileSystemGlobbing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>
///     Development-only recursive file watcher driving zero-restart live reload:
///     <list type="bullet">
///         <item><description>CSS edits (<c>Styles/</c>, <c>wwwroot/</c>, <c>AssetFolders</c>) → SSE <c>css</c> in-place swap.</description></item>
///         <item><description>Image/static asset edits → SSE <c>asset</c> bust (or reload for JS).</description></item>
///         <item><description><c>Data/</c> (non-<c>.cs</c>) &amp; <c>bevel.json</c> creates/updates/deletes → in-process <see cref="DevDataReloader" /> + SSE <c>reload</c> / <c>error</c>.</description></item>
///     </list>
///     Completely inert outside Development, during exports, or when <c>DevTools.Enabled</c>/<c>LiveReload</c> is false.
/// </summary>
internal sealed class DevFileWatcherHostedService(
    IServiceProvider services,
    IHostEnvironment environment,
    IOptions<BevelOptions> options,
    IHostApplicationLifetime lifetime,
    BevelDevWatchRegistry watchRegistry,
    DevDataReloader reloader,
    DevLiveReloadHub hub,
    ILogger<DevFileWatcherHostedService> logger) : IHostedService, IDisposable
{
    private const int DebounceMs = 80;
    private static readonly string[] IgnoredSegments =
        [".git", "bin", "obj", "node_modules", ".vs", ".idea"];
    private static readonly HashSet<string> AssetExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".svg", ".png", ".jpg", ".jpeg", ".webp", ".avif", ".gif", ".ico", ".woff", ".woff2", ".ttf", ".js", ".mjs"
    };

    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly object _watchersLock = new();
    private readonly List<(string Root, string Prefix, Matcher? Matcher)> _assetMappings = [];
    private readonly object _pendingLock = new();
    private readonly HashSet<string> _pendingPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _reloadGate = new(1, 1);
    private Timer? _debounceTimer;
    private CancellationTokenRegistration _startedReg;
    private CancellationTokenSource? _shutdownCts;
    private int _rerunPending;
    private bool _active;
    private string _contentRoot = "";
    private string _dataRoot = "";
    private string _webRoot = "";
    private string _manifestPath = "";

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!DevToolsActivation.IsActive(services) || !options.Value.DevTools.LiveReload)
            return Task.CompletedTask;

        _active = true;
        _shutdownCts = new CancellationTokenSource();
        // Start watching after ApplicationStarted so MapMinifiedAssets / startup mappings have registered.
        _startedReg = lifetime.ApplicationStarted.Register(InitializeWatchers);
        return Task.CompletedTask;
    }

    private void InitializeWatchers()
    {
        if (!_active || _shutdownCts is null || _shutdownCts.IsCancellationRequested) return;
        try
        {
            _contentRoot = Path.GetFullPath(environment.ContentRootPath);
            _dataRoot = Path.Combine(_contentRoot, "Data");
            _manifestPath = Path.Combine(_contentRoot, "bevel.json");
            var envWebRoot = (environment as IWebHostEnvironment)?.WebRootPath;
            _webRoot = Path.GetFullPath(string.IsNullOrWhiteSpace(envWebRoot)
                ? Path.Combine(_contentRoot, "wwwroot")
                : envWebRoot);

            BuildAssetMappings();

            var watchedRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Watch(string dir, bool recursive)
            {
                if (!Directory.Exists(dir)) return;
                var full = Path.GetFullPath(dir);
                if (!watchedRoots.Add(full)) return;
                try
                {
                    var fsw = new FileSystemWatcher(full)
                    {
                        IncludeSubdirectories = recursive,
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.DirectoryName,
                        InternalBufferSize = 64 * 1024
                    };
                    fsw.Changed += OnFsEvent;
                    fsw.Created += OnFsEvent;
                    fsw.Deleted += OnFsEvent;
                    fsw.Renamed += OnRenamedEvent;
                    fsw.Error += (_, e) => logger.LogDebug(e.GetException(), "Bevel file watcher error on {Dir}", full);
                    bool added;
                    lock (_watchersLock)
                    {
                        added = _shutdownCts is not null && !_shutdownCts.IsCancellationRequested;
                        if (added) _watchers.Add(fsw);
                    }
                    if (!added)
                    {
                        fsw.Dispose();
                        return;
                    }
                    try
                    {
                        if (_shutdownCts is not null && !_shutdownCts.IsCancellationRequested)
                            fsw.EnableRaisingEvents = true;
                    }
                    catch (ObjectDisposedException) { }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    logger.LogDebug(ex, "Could not watch {Dir}", full);
                }
            }

            // Watch Data/ recursively for markdown, yaml, json, csv, xml, and nested asset additions/deletions.
            Watch(_dataRoot, recursive: true);
            // Watch content root non-recursively for bevel.json changes.
            Watch(_contentRoot, recursive: false);
            // Watch wwwroot/ recursively.
            Watch(_webRoot, recursive: true);

            // Watch every AssetFolder and extension-registered asset directory (e.g. Styles/ from Bevel.Minify).
            foreach (var (root, _, _) in _assetMappings)
                Watch(root, recursive: true);

            lock (_watchersLock)
            {
                if (_shutdownCts is null || _shutdownCts.IsCancellationRequested) return;
                _debounceTimer = new Timer(OnDebounceElapsed, null, Timeout.Infinite, Timeout.Infinite);
                logger.LogDebug("Bevel live reload watching {Count} directory root(s).", _watchers.Count);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Bevel live reload could not initialize file watchers.");
        }
    }

    private void BuildAssetMappings()
    {
        _assetMappings.Clear();
        foreach (var mapping in watchRegistry.GetMappings())
        {
            var matcher = BuildMatcher(mapping.Patterns);
            _assetMappings.Add((mapping.Directory, mapping.RequestPathPrefix, matcher));
        }

        foreach (var folder in options.Value.AssetFolders)
        {
            if (string.IsNullOrWhiteSpace(folder?.Source)) continue;
            var full = Path.GetFullPath(Path.IsPathRooted(folder.Source)
                ? folder.Source
                : Path.Combine(_contentRoot, folder.Source));
            var prefix = string.IsNullOrWhiteSpace(folder.RequestPath) ? "" : folder.RequestPath.TrimEnd('/');
            _assetMappings.Add((full, prefix, BuildMatcher(folder.Patterns)));
        }
    }

    private static Matcher? BuildMatcher(IReadOnlyList<string> patterns)
    {
        if (patterns.Count == 0) return null;
        var m = new Matcher(StringComparison.OrdinalIgnoreCase);
        foreach (var raw in patterns)
        {
            var p = raw.Trim().Replace('\\', '/');
            if (string.IsNullOrEmpty(p)) continue;
            m.AddInclude(p.Contains('/') ? p : "**/" + p);
        }
        return m;
    }

    private void OnFsEvent(object sender, FileSystemEventArgs e)
    {
        QueuePath(e.FullPath);
    }

    private void OnRenamedEvent(object sender, RenamedEventArgs e)
    {
        QueuePath(e.OldFullPath);
        QueuePath(e.FullPath);
    }

    private void QueuePath(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath) || ShouldIgnore(fullPath)) return;
        lock (_pendingLock)
        {
            _pendingPaths.Add(fullPath);
            _debounceTimer?.Change(DebounceMs, Timeout.Infinite);
        }
    }

    private bool ShouldIgnore(string fullPath)
    {
        var fileName = Path.GetFileName(fullPath);
        if (string.IsNullOrEmpty(fileName)) return true;
        if (fileName.StartsWith(".bevel-output", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals(".DS_Store", StringComparison.OrdinalIgnoreCase) ||
            fileName.StartsWith(".#", StringComparison.Ordinal) ||
            fileName.EndsWith("~", StringComparison.Ordinal) ||
            fileName.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
            fileName.EndsWith(".swp", StringComparison.OrdinalIgnoreCase) ||
            fileName.EndsWith(".swx", StringComparison.OrdinalIgnoreCase))
            return true;

        var ext = Path.GetExtension(fileName);
        if (ext.Equals(".cs", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".razor", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".cshtml", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".csproj", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".props", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".targets", StringComparison.OrdinalIgnoreCase))
            return true;

        var rel = fullPath.Replace('\\', '/');
        foreach (var seg in rel.Split('/'))
            if (IgnoredSegments.Contains(seg, StringComparer.OrdinalIgnoreCase))
                return true;

        return false;
    }

    private void OnDebounceElapsed(object? state)
    {
        string[] paths;
        lock (_pendingLock)
        {
            if (_pendingPaths.Count == 0) return;
            paths = _pendingPaths.ToArray();
            _pendingPaths.Clear();
        }

        if (_shutdownCts is null || _shutdownCts.IsCancellationRequested) return;

        var cssUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var assetUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var needsDataReload = false;

        foreach (var raw in paths)
        {
            var full = Path.GetFullPath(raw);
            var ext = Path.GetExtension(full);

            // Check explicit asset/minified mappings (e.g. Styles/site.css -> /css/site.css, Data/Posts/foo.svg -> /posts/foo.svg).
            var matchedAsset = false;
            foreach (var (root, prefix, matcher) in _assetMappings)
            {
                if (!BevelOutputSafety.IsSameOrUnder(root, full)) continue;
                var rel = Path.GetRelativePath(root, full).Replace('\\', '/');
                if (rel.StartsWith("../", StringComparison.Ordinal) || rel.Split('/').Any(static s => s.StartsWith('.')))
                    continue;
                if (matcher is not null && !matcher.Match(rel).HasMatches) continue;
                var url = (prefix.Length == 0 ? "" : prefix) + "/" + rel;
                if (ext.Equals(".css", StringComparison.OrdinalIgnoreCase))
                    cssUrls.Add(url);
                else
                    assetUrls.Add(url);
                matchedAsset = true;
            }

            if (matchedAsset) continue;

            // Check wwwroot/ files.
            if (Directory.Exists(_webRoot) && BevelOutputSafety.IsSameOrUnder(_webRoot, full))
            {
                var rel = Path.GetRelativePath(_webRoot, full).Replace('\\', '/');
                if (!rel.StartsWith("../", StringComparison.Ordinal))
                {
                    var url = "/" + rel;
                    if (ext.Equals(".css", StringComparison.OrdinalIgnoreCase))
                        cssUrls.Add(url);
                    else if (AssetExtensions.Contains(ext))
                        assetUrls.Add(url);
                    continue;
                }
            }

            // Check Data/ or bevel.json.
            if (string.Equals(full, _manifestPath, StringComparison.OrdinalIgnoreCase) ||
                (BevelOutputSafety.IsSameOrUnder(_dataRoot, full) && !AssetExtensions.Contains(ext) &&
                 !ext.Equals(".css", StringComparison.OrdinalIgnoreCase)))
            {
                needsDataReload = true;
            }
        }

        if (cssUrls.Count > 0)
            hub.PublishCss(cssUrls.ToArray());

        if (assetUrls.Count > 0)
            hub.PublishAsset(assetUrls.ToArray());

        if (needsDataReload)
            _ = TriggerDataReloadAsync(_shutdownCts.Token);
    }

    /// <summary>Triggers a serialized in-process data reload and broadcasts <c>reload</c> or <c>error</c> over SSE.</summary>
    internal async Task<DevDataReloadResult> TriggerDataReloadAsync(CancellationToken ct = default)
    {
        if (!_reloadGate.Wait(0))
        {
            Interlocked.Exchange(ref _rerunPending, 1);
            return DevDataReloadResult.Noop(0);
        }

        try
        {
            DevDataReloadResult lastResult;
            do
            {
                Interlocked.Exchange(ref _rerunPending, 0);
                lastResult = await reloader.ReloadAsync(ct);
                if (lastResult.Success)
                {
                    hub.ClearError();
                    if (lastResult.DatasetCount > 0)
                        hub.PublishReload("data", lastResult.ElapsedMs, lastResult.Generation);
                }
                else if (lastResult.Error is { } err)
                {
                    hub.PublishError(err);
                }
            } while (Interlocked.Exchange(ref _rerunPending, 0) == 1 && !ct.IsCancellationRequested);

            return lastResult;
        }
        catch (OperationCanceledException)
        {
            return DevDataReloadResult.Noop(0);
        }
        finally
        {
            _reloadGate.Release();
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _shutdownCts?.Cancel();
        _startedReg.Dispose();
        List<FileSystemWatcher> toDispose;
        lock (_watchersLock)
        {
            toDispose = [.. _watchers];
            _watchers.Clear();
            _debounceTimer?.Dispose();
            _debounceTimer = null;
        }
        foreach (var w in toDispose)
        {
            w.EnableRaisingEvents = false;
            w.Dispose();
        }
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _startedReg.Dispose();
        List<FileSystemWatcher> toDispose;
        lock (_watchersLock)
        {
            toDispose = [.. _watchers];
            _watchers.Clear();
            _debounceTimer?.Dispose();
            _debounceTimer = null;
        }
        foreach (var w in toDispose) w.Dispose();
        _shutdownCts?.Dispose();
        _reloadGate.Dispose();
    }
}
