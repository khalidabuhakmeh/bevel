using System.Collections.Concurrent;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Bevel;

/// <summary>
///     Unless <see cref="BevelOptions.IsDevelopment" /> is set, the Bevel endpoints answer with the previously exported
///     file. This runs inside the endpoint
///     (an endpoint filter), so authentication, authorization (including a fallback policy), CORS, rate limiting and
///     output caching have already been
///     applied. Only manifest-listed files whose SHA-256 still matches are served; everything else renders live (warning
///     once per route).
///     <para>
///         Exactly the bytes that were verified are served: the file is read once (<c>FileShare.Read</c>), hashed,
///         compared with the manifest, and those same
///         bytes are written to the response, so a file swapped on disk cannot change what a verified request returns.
///     </para>
///     <para>
///         A bounded LRU cache keeps verified bytes (files up to 1 MB, 64 MB in total) keyed by relative path. It is
///         dropped whenever the manifest content changes
///         (compared by hash). A file that changes on disk <em>without</em> a manifest change is still served from the
///         cache as the verified bytes until eviction or
///         a manifest change; that is safe, because those bytes match the manifest. Larger files are never cached and are
///         read and verified on every request.
///     </para>
/// </summary>
internal sealed class BevelExportedFileServer(
    IServiceProvider services,
    IHostEnvironment environment,
    IOptions<BevelOptions> options,
    BevelExportRequestProvider export,
    ILogger<BevelExportedFileServer> logger)
{
    internal const int MaxCachedFileBytes = 1024 * 1024;
    internal const long MaxCacheBytes = 64L * 1024 * 1024;
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    private readonly Dictionary<string, LinkedListNode<(string Key, Cached Value)>>
        _cache = new(StringComparer.Ordinal);

    private readonly object _gate = new();
    private readonly LinkedList<(string Key, Cached Value)> _lru = new();
    private readonly ConcurrentDictionary<BevelEndpointRegistration, byte> _warned = new();
    private long _cacheBytes;

    // 0 = unresolved, 1 = false, 2 = true. A single int is read and written atomically; a bool? is two fields and a
    // concurrent reader can see HasValue = true with the default Value = false (a torn read), which silently disabled serving.
    private int _developmentMode;
    private int _enabled;
    private Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private long _generation;
    private string? _manifestHash;
    private (long Length, DateTime WriteTimeUtc)? _manifestStamp;
    private bool _manifestWarned;
    private string? _webRoot;

    /// <summary>
    ///     Whether pages are rendered live: <see cref="BevelOptions.IsDevelopment" /> when set, otherwise the Development
    ///     environment.
    ///     Resolved once, on first use (startup).
    /// </summary>
    internal bool EffectiveIsDevelopment => Resolve(ref _developmentMode,
        () => options.Value.IsDevelopment ?? environment.IsDevelopment());

    private string ModeReason => options.Value.IsDevelopment is { } explicitValue
        ? $"IsDevelopment = {(explicitValue ? "true" : "false")}"
        : $"{environment.EnvironmentName} environment";

    internal string WebRoot => _webRoot ??= ResolveWebRoot();

    private bool Enabled => Resolve(ref _enabled,
        () => !EffectiveIsDevelopment && !export.Request.Enabled && OutputIsWebRoot());

    private static bool Resolve(ref int state, Func<bool> compute)
    {
        var current = Volatile.Read(ref state);
        if (current != 0) return current == 2;
        var value = compute();
        Volatile.Write(ref state, value ? 2 : 1);
        return value;
    }

    /// <summary>The line logged once at startup stating the effective mode and why.</summary>
    public string Describe()
    {
        if (EffectiveIsDevelopment) return $"Bevel: development mode — rendering pages live ({ModeReason}).";

        return OutputIsWebRoot()
            ? $"Bevel: serving exported files from wwwroot ({ModeReason}). Set options.IsDevelopment = true to render pages live."
            : $"Bevel: rendering pages live ({ModeReason}), because OutputPath '{options.Value.OutputPath}' is not the web root, so its exported files are not served.";
    }

    private string ResolveWebRoot()
    {
        var env = services.GetService<IWebHostEnvironment>();
        var web = env?.WebRootPath;
        return Path.GetFullPath(string.IsNullOrWhiteSpace(web)
            ? Path.Combine(env?.ContentRootPath ?? Directory.GetCurrentDirectory(), "wwwroot")
            : web);
    }

    internal bool OutputIsWebRoot()
    {
        var configured = options.Value.OutputPath;
        if (string.IsNullOrWhiteSpace(configured)) return true;
        var contentRoot = services.GetService<IWebHostEnvironment>()?.ContentRootPath ??
                          Directory.GetCurrentDirectory();
        var full = Path.IsPathRooted(configured) ? configured : Path.Combine(contentRoot, configured);
        return BevelOutputSafety.SamePath(full, WebRoot);
    }

    /// <summary>Returns the response for the exported file, or <c>null</c> to let the endpoint render live.</summary>
    public async ValueTask<IResult?> TryServeAsync(HttpContext http, BevelEndpointRegistration registration)
    {
        if (!Enabled || !(HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method)))
            return null;

        var isAlias = http.GetEndpoint()?.Metadata.GetMetadata<BevelAliasMarker>() is not null;
        string relative;
        try
        {
            var route = CanonicalRoute(http.Request.Path.Value ?? "/", isAlias, options.Value.OutputStyle);
            relative = BevelOutputPathResolver.ResolveRelativeFilePath(route, options.Value.OutputStyle);
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        var (entries, generation) = await RefreshAsync();
        if (!entries.TryGetValue(relative, out var entry))
        {
            WarnOnce(registration, http,
                File.Exists(Path.Combine(WebRoot, BevelOutputManifest.PendingFileName))
                    ? "an export is in progress or was interrupted (pending journal present)"
                    : _manifestStamp is null
                        ? "there is no export manifest"
                        : "no exported file for it");
            return null;
        }

        if (TryGetCached(relative, generation) is { } cached) return new ExportedFileResult(cached);

        var full = Path.GetFullPath(Path.Combine(WebRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (BevelOutputSafety.PassesThroughLink(WebRoot, full) || !BevelOutputSafety.IsSameOrUnder(WebRoot, full))
        {
            WarnOnce(registration, http, "its exported file is missing");
            return null;
        }

        // Read once, hash those bytes, and serve those same bytes (no second read, so no window between check and use).
        var read = await ReadFileOnceAsync(full, http.RequestAborted);
        if (read is null)
        {
            WarnOnce(registration, http, "its exported file is missing");
            return null;
        }

        var (bytes, writeTime) = read.Value;
        if (BevelOutputManifest.Hash(bytes) != entry.Hash)
        {
            WarnOnce(registration, http,
                "its exported file no longer matches the export manifest (modified since export)");
            return null;
        }

        var contentType = entry.ContentType ??
                          (ContentTypes.TryGetContentType(full, out var ct) ? ct : "application/octet-stream");
        var verified = new Cached(bytes, entry.Hash, new DateTimeOffset(writeTime, TimeSpan.Zero), contentType,
            entry.Status);
        if (bytes.Length <= MaxCachedFileBytes) AddToCache(relative, verified, generation);
        return new ExportedFileResult(verified);
    }

    private static async Task<(byte[] Bytes, DateTime WriteTimeUtc)?> ReadFileOnceAsync(string path,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true);
            var writeTime = File.GetLastWriteTimeUtc(path);
            var bytes = new byte[stream.Length];
            await stream.ReadExactlyAsync(bytes, cancellationToken);
            if (stream.ReadByte() != -1) return null; // grew while reading: not what was measured
            return (bytes, writeTime);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private Cached? TryGetCached(string relative, long generation)
    {
        lock (_gate)
        {
            if (generation != _generation || !_cache.TryGetValue(relative, out var node)) return null;
            _lru.Remove(node);
            _lru.AddFirst(node);
            return node.Value.Value;
        }
    }

    private void AddToCache(string relative, Cached value, long generation)
    {
        lock (_gate)
        {
            if (generation !=
                _generation) // the manifest changed while this file was being verified: do not cache against the old one
                return;
            if (_cache.Remove(relative, out var existing))
            {
                _lru.Remove(existing);
                _cacheBytes -= existing.Value.Value.Bytes.Length;
            }

            _cache[relative] = _lru.AddFirst((relative, value));
            _cacheBytes += value.Bytes.Length;
            while (_cacheBytes > MaxCacheBytes && _lru.Last is { } last)
            {
                _lru.RemoveLast();
                _cache.Remove(last.Value.Key);
                _cacheBytes -= last.Value.Value.Bytes.Length;
            }
        }
    }

    /// <summary>The request path reduced to the mapped route: alias suffixes (<c>.html</c>, <c>/index.html</c>) removed.</summary>
    internal static string CanonicalRoute(string path, bool isAlias, BevelOutputStyle style)
    {
        var route = BevelRouteTemplate.NormalizeRoute(path);
        if (!isAlias) return route;

        if (route.EndsWith("/index.html", StringComparison.OrdinalIgnoreCase))
            route = route.Length == "/index.html".Length ? "/" : route[..^"/index.html".Length];
        else if (style == BevelOutputStyle.FlatHtml && route.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            route = route[..^".html".Length];
        return route;
    }

    /// <summary>
    ///     Returns the current manifest entries and cache generation, reloading when the manifest file changed (compared
    ///     by content hash).
    /// </summary>
    private async ValueTask<(Dictionary<string, Entry> Entries, long Generation)> RefreshAsync()
    {
        var path = Path.Combine(WebRoot, BevelOutputManifest.FileName);
        // An interrupted or running export leaves a pending journal: the manifest is not final, nothing is verified.
        if (File.Exists(Path.Combine(WebRoot, BevelOutputManifest.PendingFileName)))
            return (new Dictionary<string, Entry>(StringComparer.Ordinal), -1);
        var info = new FileInfo(path);
        (long, DateTime)? stamp = info.Exists ? (info.Length, info.LastWriteTimeUtc) : null;
        lock (_gate)
        {
            if (Equals(stamp, _manifestStamp)) return (_entries, _generation);
        }

        string? json = null;
        string? hash = null;
        if (stamp is not null)
            try
            {
                var bytes = await File.ReadAllBytesAsync(path);
                json = Encoding.UTF8.GetString(bytes);
                hash = BevelOutputManifest.Hash(bytes);
            }
            catch (IOException)
            {
                stamp = null;
            }

        lock (_gate)
        {
            if (Equals(stamp, _manifestStamp)) return (_entries, _generation);

            _manifestStamp = stamp;
            if (hash is not null && hash == _manifestHash)
                return (_entries, _generation); // touched but identical: verified content stays valid

            var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
            if (json is not null)
                try
                {
                    var loaded = BevelOutputManifest.Parse(WebRoot, json, path);
                    foreach (var (rel, fileHash) in loaded.Files)
                    {
                        loaded.Meta.TryGetValue(rel, out var meta);
                        entries[rel] = new Entry(fileHash, meta?.ContentType, meta?.Status is { } s and > 0 ? s : 200);
                    }
                }
                catch (InvalidOperationException ex)
                {
                    if (!_manifestWarned)
                    {
                        _manifestWarned = true;
                        logger.LogWarning("Bevel cannot serve exported files: {Reason}", ex.Message);
                    }
                }

            _manifestHash = hash;
            _entries = entries;
            _generation++;
            _cache.Clear();
            _lru.Clear();
            _cacheBytes = 0;
            return (entries, _generation);
        }
    }

    private void WarnOnce(BevelEndpointRegistration registration, HttpContext http, string reason)
    {
        if (_warned.ContainsKey(registration) || registration.IsExcludedFromExport ||
            !_warned.TryAdd(registration, 0)) return;
        logger.LogWarning(
            "Serving {Path} live: {Reason}. Run `dotnet run -- --bevel-build` before publishing (or set BevelExportOnPublish), or enable IsDevelopment.",
            http.Request.Path.Value, reason);
    }

    private sealed record Entry(string Hash, string? ContentType, int Status);

    private sealed record Cached(
        byte[] Bytes,
        string Hash,
        DateTimeOffset LastModified,
        string ContentType,
        int Status);

    private sealed class ExportedFileResult(Cached file) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            var request = httpContext.Request;
            var response = httpContext.Response;
            var etag = new EntityTagHeaderValue($"\"{file.Hash}\"");
            var modified =
                new DateTimeOffset(file.LastModified.Ticks - file.LastModified.Ticks % TimeSpan.TicksPerSecond,
                    TimeSpan.Zero);

            // Under status-code / exception-handler re-execution this is the body for a different URL: keep the original status,
            // send no validators and never answer 304.
            var reexecuting = BevelReexecution.IsReexecuting(httpContext);
            if (!reexecuting)
            {
                response.Headers.ETag = etag.ToString();
                response.Headers.LastModified = modified.ToString("r");

                if (file.Status == StatusCodes.Status200OK && IsNotModified(request, etag, modified))
                {
                    response.StatusCode = StatusCodes.Status304NotModified;
                    return;
                }
            }

            BevelReexecution.ApplyStatus(httpContext, file.Status);
            response.ContentType = file.ContentType;
            response.ContentLength = file.Bytes.Length;
            if (HttpMethods.IsHead(request.Method)) return;
            await response.Body.WriteAsync(file.Bytes, httpContext.RequestAborted);
        }

        private static bool IsNotModified(HttpRequest request, EntityTagHeaderValue etag, DateTimeOffset modified)
        {
            var headers = request.GetTypedHeaders();
            if (headers.IfNoneMatch is { Count: > 0 } none)
                return none.Any(t => t == EntityTagHeaderValue.Any || t.Compare(etag, false));
            return headers.IfModifiedSince is { } since && modified <= since;
        }
    }
}
