using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Bevel.SocialCards.Internal;

internal sealed record SocialCardCacheEntry(string FullKey, List<SocialCardCacheAsset> Assets, List<string> Misses);

internal sealed record SocialCardCacheAsset(string Url, string Sha256);

internal sealed record SocialCardCacheResult(byte[] Png, bool Hit);

/// <summary>
/// Persistent content-addressed cache. <c>{dir}/index.json</c> maps pre-key → entry (full key, served assets, misses);
/// PNGs live at <c>{dir}/blobs/{fullKey}.png</c>. A lookup validates the previous render's dependencies: every recorded
/// asset is re-resolved and re-hashed (must be unchanged) and every recorded miss must still be missing. Safe for parallel use;
/// a corrupt or missing index is treated as empty.
/// </summary>
internal sealed class SocialCardCache
{
    public const string DefaultRelativePath = "obj/bevel/social-card-cache";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly string _directory;
    private readonly bool _enabled;
    private readonly ILogger? _logger;
    private readonly object _lock = new();
    private Dictionary<string, SocialCardCacheEntry>? _index;
    private readonly HashSet<string> _touched = new(StringComparer.Ordinal);
    private bool _dirty;
    private readonly LinkedList<(string Key, byte[] Png)> _lru = new();
    private readonly Dictionary<string, LinkedListNode<(string Key, byte[] Png)>> _lruMap = new(StringComparer.Ordinal);

    /// <summary>Maximum PNGs kept in memory in front of the blob files (dev serving).</summary>
    public const int MemoryCapacity = 64;

    /// <summary>Number of PNGs currently held in memory.</summary>
    public int MemoryCount { get { lock (_lock) return _lru.Count; } }

    public SocialCardCache(string directory, bool enabled = true, ILogger? logger = null)
    {
        _directory = directory;
        _enabled = enabled;
        _logger = logger;
    }

    public bool Enabled => _enabled;

    private void Log(string detail) =>
        _logger?.LogDebug(Diagnostics.EventFor(Diagnostics.CacheUnreadable), "{Message}", Diagnostics.CacheMessage(detail));

    /// <summary>Resolves a cache path: null → default, relative → under the content root.</summary>
    public static string ResolveDirectory(string? cachePath, string contentRoot)
    {
        var p = string.IsNullOrWhiteSpace(cachePath) ? DefaultRelativePath : cachePath;
        return Path.GetFullPath(p, contentRoot);
    }

    /// <summary>Cache keys are SHA-256 hex (64 lowercase hex characters); anything else never reaches the file system.</summary>
    internal static bool IsValidKey(string? key)
    {
        if (key is not { Length: 64 }) return false;
        foreach (var c in key)
        {
            if (!(c is >= '0' and <= '9' or >= 'a' and <= 'f')) return false;
        }
        return true;
    }

    private string BlobPath(string fullKey) => Path.Combine(_directory, "blobs", fullKey + ".png");

    private string IndexPath => Path.Combine(_directory, "index.json");

    /// <summary>Returns the cached PNG for <paramref name="preKey"/> if its dependencies are unchanged; otherwise null.</summary>
    public async ValueTask<byte[]?> TryGetAsync(string preKey, ISocialCardAssetSource assets, CancellationToken cancellationToken = default)
    {
        if (!_enabled || !IsValidKey(preKey)) return null;
        SocialCardCacheEntry? entry;
        lock (_lock) entry = LoadIndex().GetValueOrDefault(preKey);
        if (entry is null) return null;

        foreach (var a in entry.Assets)
        {
            var current = await assets.TryGetAsync(a.Url, cancellationToken).ConfigureAwait(false);
            if (current is null || !string.Equals(current.Sha256, a.Sha256, StringComparison.Ordinal)) return null;
        }
        foreach (var m in entry.Misses)
        {
            if (await assets.TryGetAsync(m, cancellationToken).ConfigureAwait(false) is not null) return null;
        }

        var inMemory = MemoryGet(entry.FullKey);
        if (inMemory is not null)
        {
            lock (_lock) _touched.Add(preKey);
            return inMemory;
        }

        if (!IsValidKey(entry.FullKey)) return null;
        byte[] png;
        try
        {
            png = await File.ReadAllBytesAsync(BlobPath(entry.FullKey), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log($"blob {entry.FullKey} unreadable ({ex.Message})");
            return null;
        }

        MemoryPut(entry.FullKey, png);
        lock (_lock) _touched.Add(preKey);
        return png;
    }

    /// <summary>Stores a rendered image (blob written atomically now; index on <see cref="Flush"/>).</summary>
    public async ValueTask StoreAsync(string preKey, SocialCardRenderOutput output, CancellationToken cancellationToken = default)
    {
        if (!_enabled || !IsValidKey(preKey)) return;
        var fullKey = SocialCardCacheKey.FullKey(preKey, output.ServedAssets, output.Misses);
        try
        {
            var blob = BlobPath(fullKey);
            if (!File.Exists(blob))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(blob)!);
                await WriteAtomicAsync(blob, output.Png, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log($"write failed ({ex.Message})");
            return;
        }

        MemoryPut(fullKey, output.Png);
        var entry = new SocialCardCacheEntry(
            fullKey,
            output.ServedAssets.Select(a => new SocialCardCacheAsset(a.Url, a.Sha256 ?? "")).ToList(),
            output.Misses.ToList());
        lock (_lock)
        {
            LoadIndex()[preKey] = entry;
            _touched.Add(preKey);
            _dirty = true;
        }
    }

    /// <summary>Cache lookup, otherwise render and store. Disabled cache always renders.</summary>
    public async ValueTask<SocialCardCacheResult> GetOrRenderAsync(
        string preKey, ISocialCardAssetSource assets,
        Func<CancellationToken, ValueTask<SocialCardRenderOutput>> render, CancellationToken cancellationToken = default)
    {
        var hit = await TryGetAsync(preKey, assets, cancellationToken).ConfigureAwait(false);
        if (hit is not null) return new SocialCardCacheResult(hit, true);
        var output = await render(cancellationToken).ConfigureAwait(false);
        await StoreAsync(preKey, output, cancellationToken).ConfigureAwait(false);
        return new SocialCardCacheResult(output.Png, false);
    }

    /// <summary>Saves the index. With <paramref name="prune"/>, drops entries and blobs not used since this cache was created (end of a full export).</summary>
    public void Flush(bool prune = false)
    {
        if (!_enabled) return;
        lock (_lock)
        {
            var index = LoadIndex();
            if (prune)
            {
                foreach (var k in index.Keys.Where(k => !_touched.Contains(k)).ToList())
                {
                    index.Remove(k);
                    _dirty = true;
                }
                var keep = index.Values.Select(e => e.FullKey).ToHashSet(StringComparer.Ordinal);
                try
                {
                    var blobs = Path.Combine(_directory, "blobs");
                    if (Directory.Exists(blobs))
                    {
                        foreach (var f in Directory.EnumerateFiles(blobs, "*.png"))
                        {
                            if (!keep.Contains(Path.GetFileNameWithoutExtension(f))) TryDelete(f);
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Log($"prune failed ({ex.Message})");
                }
            }

            // Usage tracking is per export: the next export starts from nothing so cards removed since are pruned then.
            if (prune) _touched.Clear();

            if (!_dirty && File.Exists(IndexPath)) return;
            try
            {
                Directory.CreateDirectory(_directory);
                WriteAtomicAsync(IndexPath, JsonSerializer.SerializeToUtf8Bytes(index, Json), default).AsTask().GetAwaiter().GetResult();
                _dirty = false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log($"index not saved ({ex.Message})");
            }
        }
    }

    private byte[]? MemoryGet(string fullKey)
    {
        lock (_lock)
        {
            if (!_lruMap.TryGetValue(fullKey, out var node)) return null;
            _lru.Remove(node);
            _lru.AddFirst(node);
            return node.Value.Png;
        }
    }

    private void MemoryPut(string fullKey, byte[] png)
    {
        lock (_lock)
        {
            if (_lruMap.TryGetValue(fullKey, out var existing)) _lru.Remove(existing);
            _lruMap[fullKey] = _lru.AddFirst((fullKey, png));
            while (_lru.Count > MemoryCapacity)
            {
                _lruMap.Remove(_lru.Last!.Value.Key);
                _lru.RemoveLast();
            }
        }
    }

    private Dictionary<string, SocialCardCacheEntry> LoadIndex()
    {
        if (_index is not null) return _index;
        try
        {
            if (File.Exists(IndexPath))
            {
                _index = JsonSerializer.Deserialize<Dictionary<string, SocialCardCacheEntry>>(File.ReadAllBytes(IndexPath));
                if (_index is not null && _index.Values.Any(e => e?.Assets is null || e.Misses is null || e.FullKey is null)) _index = null;
                if (_index is not null)
                {
                    var bad = _index.Where(kv => !IsValidKey(kv.Key) || !IsValidKey(kv.Value.FullKey)).Select(kv => kv.Key).ToList();
                    foreach (var k in bad)
                    {
                        Log("index entry with an invalid key ignored");
                        _index.Remove(k);
                        _dirty = true;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Log($"index unreadable, rebuilding ({ex.Message})");
            _index = null;
        }
        return _index ??= new Dictionary<string, SocialCardCacheEntry>(StringComparer.Ordinal);
    }

    private static async ValueTask WriteAtomicAsync(string path, byte[] bytes, CancellationToken ct)
    {
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(tmp, bytes, ct).ConfigureAwait(false);
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            TryDelete(tmp);
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
