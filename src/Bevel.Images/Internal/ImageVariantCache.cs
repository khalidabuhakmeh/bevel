using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Bevel.Images.Internal;

/// <summary>Result category of <see cref="ImageVariantCache.GetOrCreateAsync"/>.</summary>
internal enum VariantOutcome
{
    /// <summary>A WebP exists in the cache and is smaller than the source.</summary>
    Kept,

    /// <summary>The encoded WebP was not smaller than the source; no file is kept.</summary>
    DroppedLarger,

    /// <summary>The source is served as-is (animated, SVG, WebP, too large, unreadable). Not cached.</summary>
    PassThrough,
}

internal sealed record ImageVariantResult(
    VariantOutcome Outcome,
    string? Path,
    int Width,
    int Height,
    long Bytes,
    string? Key,
    bool CacheHit,
    PassThroughReason PassThrough = PassThroughReason.None,
    string? Message = null)
{
    public bool Kept => Outcome == VariantOutcome.Kept;
}

internal sealed record ImageVariantSidecar(string Outcome, int Width, int Height, long Bytes, string? Sha256 = null);

/// <summary>
/// Persistent content-addressed cache at <c>{ContentRoot}/obj/bevel-images/v1/{key[0..2]}/{key}.webp|avif</c> with a JSON sidecar.
/// Key = SHA-256(source bytes, EncoderVersion, VariantSpec.CacheKey) as lowercase hex. Concurrent callers for one key
/// share one encode; writes are temp-file + atomic rename, so two processes may share the directory.
/// </summary>
internal sealed class ImageVariantCache
{
    public const string DefaultRelativePath = "obj/bevel-images/v1";

    private readonly IImageEncoder _encoder;
    private readonly string _directory;
    private readonly ILogger? _logger;

    private readonly ConcurrentDictionary<string, Lazy<Task<ImageVariantResult>>> _inflight =
        new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<string, Lazy<Task<ImageProbe>>> _probes = new(StringComparer.Ordinal);
    private int _encodeCount;
    private int _hitCount;

    public ImageVariantCache(IImageEncoder encoder, string contentRoot, ILogger? logger = null)
    {
        _encoder = encoder;
        _directory = ResolveDirectory(contentRoot);
        _logger = logger;
    }

    /// <summary>Number of encoder invocations made by this instance.</summary>
    public int EncodeCount => Volatile.Read(ref _encodeCount);

    /// <summary>Number of lookups answered from a valid cache entry by this instance.</summary>
    public int HitCount => Volatile.Read(ref _hitCount);

    public string Directory => _directory;

    /// <summary>Same resolution as the SocialCards cache: relative paths live under the content root.</summary>
    public static string ResolveDirectory(string contentRoot) =>
        System.IO.Path.GetFullPath(DefaultRelativePath, contentRoot);

    internal static bool IsValidKey(string? key)
    {
        if (key is not { Length: 64 }) return false;
        foreach (var c in key)
        {
            if (!(c is >= '0' and <= '9' or >= 'a' and <= 'f')) return false;
        }

        return true;
    }

    /// <summary>Cache key for a source content hash and spec.</summary>
    public string ComputeKey(string contentHash, VariantSpec spec)
    {
        var text = $"{contentHash}\n{_encoder.EncoderVersionFor(spec.Format)}\n{spec.CacheKey}";
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    public string WebPPath(string key) => VariantPath(key, OutputFormat.WebP);

    /// <summary>Cache file of a key: <c>{key}.webp</c> or <c>{key}.avif</c> (keys already differ per format; the extension makes the file self-describing).</summary>
    public string VariantPath(string key, OutputFormat format) =>
        System.IO.Path.Combine(_directory, key[..2], key + (format == OutputFormat.Avif ? ".avif" : ".webp"));

    private string SidecarPath(string key) => System.IO.Path.Combine(_directory, key[..2], key + ".json");

    /// <summary>
    /// Returns the cached variant for <paramref name="sourcePath"/> and <paramref name="spec"/>, encoding at most once per key.
    /// The source is read once into a private read-only snapshot while hashing; the key, probe and encode all use that snapshot,
    /// so a source modified mid-call can never produce output that disagrees with its key.
    /// </summary>
    public async Task<ImageVariantResult> GetOrCreateAsync(string sourcePath, VariantSpec spec,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // SVG is decided by file name, so it never reaches the content-keyed cache (identical bytes under .jpg must not alias it).
        if (HasSvgExtension(sourcePath))
        {
            return new ImageVariantResult(VariantOutcome.PassThrough, null, 0, 0, 0, null, false,
                PassThroughReason.Svg, "SVG is passed through.");
        }

        var fullPath = System.IO.Path.GetFullPath(sourcePath);
        var snapshot = await SnapshotAsync(fullPath, cancellationToken).ConfigureAwait(false);
        if (snapshot is null)
        {
            return new ImageVariantResult(VariantOutcome.PassThrough, null, 0, 0, 0, null, false,
                PassThroughReason.TooLarge,
                $"Source is larger than the {MeziantouImageEncoder.MaxSourceBytes} byte limit.");
        }

        var holder = new SnapshotHolder(snapshot.Path);
        try
        {
            var key = ComputeKey(snapshot.Hash, spec);
            var lazy = _inflight.GetOrAdd(key, k =>
            {
                Lazy<Task<ImageVariantResult>>? self = null;
                self = new Lazy<Task<ImageVariantResult>>(
                    () => RunOwnedAsync(holder, k, snapshot, fullPath, spec, self!),
                    LazyThreadSafetyMode.ExecutionAndPublication);
                return self;
            });
            try
            {
                return await lazy.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                if (lazy.IsValueCreated && lazy.Value.IsCompleted)
                    _inflight.TryRemove(new KeyValuePair<string, Lazy<Task<ImageVariantResult>>>(key, lazy));
            }
        }
        finally
        {
            // If our factory never ran (another caller owned the key) or we were cancelled before it took over, clean up here.
            if (!holder.Taken) DeleteQuiet(snapshot.Path);
        }
    }

    private sealed class SnapshotHolder(string path)
    {
        public string Path { get; } = path;
        public volatile bool Taken;
    }

    private sealed record Snapshot(string Path, string Hash, long Length);

    private async Task<ImageVariantResult> RunOwnedAsync(SnapshotHolder holder, string key, Snapshot snapshot,
        string sourcePath, VariantSpec spec, Lazy<Task<ImageVariantResult>> self)
    {
        holder.Taken = true;
        try
        {
            return await CreateAsync(key, snapshot, sourcePath, spec).ConfigureAwait(false);
        }
        finally
        {
            DeleteQuiet(snapshot.Path);
            // Remove on completion (success, fault, or all callers cancelled), but only this exact entry so
            // a stale completion can never evict newer work for the same key.
            _inflight.TryRemove(new KeyValuePair<string, Lazy<Task<ImageVariantResult>>>(key, self));
        }
    }

    /// <summary>Copies the source into a private snapshot while hashing the very bytes copied (one read).</summary>
    private async Task<Snapshot?> SnapshotAsync(string fullPath, CancellationToken ct)
    {
        var tmpDir = System.IO.Path.Combine(_directory, "tmp");
        System.IO.Directory.CreateDirectory(tmpDir);
        var path = System.IO.Path.Combine(tmpDir, Guid.NewGuid().ToString("N") + ".src");
        try
        {
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long length = 0;
            var tooLarge = false;
            await using (var input = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
                             FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920,
                             FileOptions.Asynchronous))
            {
                var buffer = new byte[81920];
                int n;
                while ((n = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    if (length + n > MeziantouImageEncoder.MaxSourceBytes)
                    {
                        tooLarge = true;
                        break;
                    }

                    hasher.AppendData(buffer, 0, n);
                    await output.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                    length += n;
                }
            }

            if (tooLarge)
            {
                DeleteQuiet(path);
                return null;
            }

            try
            {
                File.SetAttributes(path, FileAttributes.ReadOnly);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            return new Snapshot(path, Convert.ToHexStringLower(hasher.GetHashAndReset()), length);
        }
        catch
        {
            DeleteQuiet(path);
            throw;
        }
    }

    private async Task<ImageVariantResult> CreateAsync(string key, Snapshot snapshot, string sourcePath,
        VariantSpec spec)
    {
        // Shared work runs without any single caller's token so one cancelled caller cannot fail the others.
        var ct = CancellationToken.None;
        var cached = await TryReadAsync(key, snapshot.Length, spec.Format, ct).ConfigureAwait(false);
        if (cached is not null) return cached;

        var probe = await ProbeAsync(snapshot.Path, sourcePath, snapshot.Hash, ct).ConfigureAwait(false);
        if (probe.ShouldPassThrough)
        {
            return new ImageVariantResult(VariantOutcome.PassThrough, null, probe.Width, probe.Height, 0, null, false,
                probe.PassThrough, probe.Message);
        }

        var sourceLength = snapshot.Length;
        using var output = new MemoryStream();
        EncodeResult encoded;
        Interlocked.Increment(ref _encodeCount);
        await using (var input = new FileStream(snapshot.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
                         FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            encoded = await _encoder.EncodeAsync(input, spec, output, sourcePath, ct).ConfigureAwait(false);
        }

        if (!encoded.Encoded)
        {
            return new ImageVariantResult(VariantOutcome.PassThrough, null, encoded.Width, encoded.Height, 0, null,
                false,
                encoded.PassThrough, encoded.Message);
        }

        var bytes = output.ToArray();
        Directory_Create(key, spec.Format);
        if (bytes.Length >= sourceLength)
        {
            var dropped = new ImageVariantSidecar(nameof(VariantOutcome.DroppedLarger), encoded.Width, encoded.Height,
                bytes.Length);
            await WriteAtomicAsync(SidecarPath(key), JsonSerializer.SerializeToUtf8Bytes(dropped), ct)
                .ConfigureAwait(false);
            // A stale variant from an earlier invalid entry must not linger beside a dropped sidecar.
            DeleteQuiet(VariantPath(key, spec.Format));
            return new ImageVariantResult(VariantOutcome.DroppedLarger, null, encoded.Width, encoded.Height,
                bytes.Length, key, false);
        }

        // The variant first, sidecar second: a sidecar never points at a missing file.
        await WriteAtomicAsync(VariantPath(key, spec.Format), bytes, ct).ConfigureAwait(false);
        var kept = new ImageVariantSidecar(nameof(VariantOutcome.Kept), encoded.Width, encoded.Height, bytes.Length,
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        await WriteAtomicAsync(SidecarPath(key), JsonSerializer.SerializeToUtf8Bytes(kept), ct).ConfigureAwait(false);
        return new ImageVariantResult(VariantOutcome.Kept, VariantPath(key, spec.Format), encoded.Width, encoded.Height, bytes.Length,
            key, false);
    }

    private void Directory_Create(string key, OutputFormat format) =>
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(VariantPath(key, format))!);

    /// <summary>Largest sidecar accepted; real ones are ~150 bytes.</summary>
    internal const int MaxSidecarBytes = 4096;

    private async Task<ImageVariantResult?> TryReadAsync(string key, long sourceLength, OutputFormat format, CancellationToken ct)
    {
        try
        {
            var sidecarPath = SidecarPath(key);
            var info = new FileInfo(sidecarPath);
            if (!info.Exists || info.Length > MaxSidecarBytes) return null;
            byte[] json;
            await using (var fs = new FileStream(sidecarPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024,
                             FileOptions.Asynchronous))
            {
                json = new byte[MaxSidecarBytes + 1];
                var read = 0;
                int n;
                while (read < json.Length &&
                       (n = await fs.ReadAsync(json.AsMemory(read), ct).ConfigureAwait(false)) > 0) read += n;
                if (read > MaxSidecarBytes) return null;
                json = json[..read];
            }

            var s = JsonSerializer.Deserialize<ImageVariantSidecar>(json);
            if (s is null || s.Width <= 0 || s.Height <= 0 || s.Bytes <= 0) return null;
            if (s.Outcome == nameof(VariantOutcome.DroppedLarger))
            {
                // A dropped entry means the encoded output was not smaller than the source.
                if (s.Bytes < sourceLength) return null;
                Interlocked.Increment(ref _hitCount);
                return new ImageVariantResult(VariantOutcome.DroppedLarger, null, s.Width, s.Height, s.Bytes, key,
                    true);
            }

            if (s.Outcome == nameof(VariantOutcome.Kept))
            {
                if (s.Bytes >= sourceLength || s.Bytes > MeziantouImageEncoder.MaxSourceBytes) return null;
                if (s.Sha256 is not { Length: 64 } || !s.Sha256.All(Uri.IsHexDigit)) return null;
                if (!await VerifyAsync(VariantPath(key, format), format, s, ct).ConfigureAwait(false)) return null;
                Interlocked.Increment(ref _hitCount);
                return new ImageVariantResult(VariantOutcome.Kept, VariantPath(key, format), s.Width, s.Height, s.Bytes, key,
                    true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
                                       or NotSupportedException)
        {
            _logger?.LogDebug("Image cache entry {Key} unreadable ({Message}); re-encoding.", key, ex.Message);
        }

        return null;
    }

    /// <summary>Checks size, SHA-256 and (via the encoder's bounded probe) that the file is a still a (non-animated) file of <paramref name="format"/> with the recorded dimensions.</summary>
    private async Task<bool> VerifyAsync(string path, OutputFormat format, ImageVariantSidecar s, CancellationToken ct)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length != s.Bytes) return false;
        await using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
                         FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false));
            if (!string.Equals(hash, s.Sha256, StringComparison.OrdinalIgnoreCase)) return false;
        }

        await using var probeStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        var probe = await _encoder.ProbeAsync(probeStream, path, ct).ConfigureAwait(false);
        return probe.Format == (format == OutputFormat.Avif ? SourceImageFormat.Avif : SourceImageFormat.WebP) && !probe.IsAnimated && probe.Width == s.Width &&
               probe.Height == s.Height;
    }

    /// <summary>Probe results are cached by content hash (the hash itself is cached per path, length and mtime).</summary>
    private async Task<ImageProbe> ProbeAsync(string snapshotPath, string fileName, string hash, CancellationToken ct)
    {
        var lazy = _probes.GetOrAdd(hash, _ => new Lazy<Task<ImageProbe>>(async () =>
        {
            await using var s = new FileStream(snapshotPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            return await _encoder.ProbeAsync(s, fileName, ct).ConfigureAwait(false);
        }, LazyThreadSafetyMode.ExecutionAndPublication));
        try
        {
            return await lazy.Value.ConfigureAwait(false);
        }
        catch
        {
            _probes.TryRemove(new KeyValuePair<string, Lazy<Task<ImageProbe>>>(hash, lazy));
            throw;
        }
    }

    private static bool HasSvgExtension(string? name) =>
        name is not null && (name.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) ||
                             name.EndsWith(".svgz", StringComparison.OrdinalIgnoreCase));

    private static void DeleteQuiet(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static async Task WriteAtomicAsync(string path, byte[] bytes, CancellationToken ct)
    {
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(tmp, bytes, ct).ConfigureAwait(false);
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
