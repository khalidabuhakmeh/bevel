using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.Pagefind.Internal;

/// <summary>
///     Resolves the Pagefind executable: an explicit path, or a downloaded, checksum-verified binary in a per-user cache that is
///     re-verified on every use. Implements the amended security design (A1–A10, rounds 3–4):
///     <c>docs</c> in <c>.weave/research/pagefind-security-review.md</c>. Settings precedence is environment, then option, then default.
/// </summary>
internal sealed class PagefindBinaryResolver : IPagefindBinaryResolver
{
    internal const string EntryFileName = "entry.json";
    private const string LockFileName = ".lock";
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    private readonly IOptions<BevelPagefindOptions> _options;
    private readonly ILogger<PagefindBinaryResolver> _logger;
    private readonly IPagefindEnvironment _env;
    private readonly PagefindDownloader _downloader;
    private int _versionWarned;

    /// <summary>How long to wait for another process holding the cache lock.</summary>
    internal TimeSpan LockTimeout { get; set; } = TimeSpan.FromMinutes(2);

    public PagefindBinaryResolver(IOptions<BevelPagefindOptions> options, ILogger<PagefindBinaryResolver> logger)
        : this(options, logger, new SystemPagefindEnvironment(), PagefindDownloader.CreateDefault())
    {
    }

    internal PagefindBinaryResolver(IOptions<BevelPagefindOptions> options, ILogger<PagefindBinaryResolver> logger, IPagefindEnvironment env, PagefindDownloader downloader)
    {
        _options = options;
        _logger = logger;
        _env = env;
        _downloader = downloader;
    }

    private sealed record Policy(PagefindTrust Trust, string? ExpectedArchiveSha256);

    internal sealed record CacheEntry(string Version, string Rid, string AssetName, string ArchiveSha256, string BinarySha256, string Trust);

    public async ValueTask<PagefindBinary> ResolveAsync(CancellationToken cancellationToken)
    {
        var o = _options.Value;

        // A10: explicit path wins, is trusted as given, never cached.
        var explicitPath = Setting("BEVEL_PAGEFIND_PATH") ?? NullIfBlank(o.BinaryPath);
        if (explicitPath is not null)
        {
            var full = Path.GetFullPath(explicitPath);
            if (!File.Exists(full))
                throw new BevelPagefindException(Diagnostics.BinaryUnavailable, $"The configured Pagefind binary '{full}' does not exist.");
            Log(LogLevel.Information, Diagnostics.BinaryUnavailable, $"Using user-supplied Pagefind binary '{full}' (user-supplied binary, not verified).", plain: true);
            return new PagefindBinary(full, null, PagefindTrust.UserSupplied);
        }

        var rid = _env.Rid ?? throw new BevelPagefindException(Diagnostics.BinaryUnavailable,
            "Pagefind has no prebuilt binary for this operating system or architecture. Install Pagefind yourself and set BEVEL_PAGEFIND_PATH (or BevelPagefindOptions.BinaryPath).");

        var version = Setting("BEVEL_PAGEFIND_VERSION") ?? NullIfBlank(o.Version) ?? PagefindAssets.PinnedVersion;
        if (!PagefindAssets.VersionPattern().IsMatch(version))
            throw new BevelPagefindException(Diagnostics.InvalidOptions, $"Pagefind version '{version}' must look like 1.2.3 or 1.2.3-beta.1.");
        var sha = Setting("BEVEL_PAGEFIND_SHA256") ?? NullIfBlank(o.Sha256);
        if (sha is not null && !PagefindAssets.Sha256Pattern().IsMatch(sha))
            throw new BevelPagefindException(Diagnostics.InvalidOptions, "The Pagefind SHA-256 must be exactly 64 hexadecimal characters.");
        var offline = ParseBool("BEVEL_PAGEFIND_OFFLINE") ?? o.Offline;
        var allowUnverified = ParseBool("BEVEL_PAGEFIND_ALLOW_UNVERIFIED") ?? false;
        var cacheRoot = Path.GetFullPath(Setting("BEVEL_PAGEFIND_CACHE") ?? NullIfBlank(o.CacheDirectory) ?? _env.DefaultCacheDirectory);

        var assetName = PagefindAssets.AssetName(version, rid);
        var assetUrl = new Uri(PagefindAssets.AssetUrl(version, rid));
        var policy = await DecidePolicyAsync(version, rid, assetName, assetUrl, sha, offline, allowUnverified, cancellationToken).ConfigureAwait(false);

        if (!string.Equals(version, PagefindAssets.PinnedVersion, StringComparison.Ordinal)
            && Interlocked.Exchange(ref _versionWarned, 1) == 0)
        {
            Log(LogLevel.Warning, Diagnostics.VersionMayBeIncompatible,
                $"Pagefind {version} differs from the version Bevel.Pagefind is tested with ({PagefindAssets.PinnedVersion}); the index or <PagefindSearch /> UI may be incompatible.");
        }

        var entryDir = Path.Combine(cacheRoot, version, rid);
        if (offline && !Directory.Exists(entryDir))
            throw Offline(version);

        if (!offline) CreateDirectories(entryDir);
        RequireTrustedPath(entryDir, null, cacheRoot);

        await using var cacheLock = await AcquireLockAsync(entryDir, cancellationToken).ConfigureAwait(false);

        var binaryPath = Path.Combine(entryDir, PagefindAssets.BinaryName(rid));
        var hit = await TryUseCachedAsync(entryDir, binaryPath, cacheRoot, version, rid, assetName, policy, cancellationToken).ConfigureAwait(false);
        if (hit is not null) return Report(hit, version, policy.Trust);
        if (offline) throw Offline(version);

        // Miss or corrupt: remove what is there and acquire again, under the lock (A5).
        DeleteEntry(entryDir, binaryPath);
        var archive = await _downloader.GetAsync(assetUrl, PagefindDownloader.MaxDownloadBytes, cancellationToken).ConfigureAwait(false);
        var archiveHash = Convert.ToHexStringLower(SHA256.HashData(archive));
        if (policy.ExpectedArchiveSha256 is not null && !HashEquals(archiveHash, policy.ExpectedArchiveSha256))
            throw new BevelPagefindException(Diagnostics.ChecksumMismatch,
                $"The downloaded {assetName} has SHA-256 {archiveHash}, expected {policy.ExpectedArchiveSha256} ({policy.Trust.ToWire()}). Nothing was cached.");

        var temp = Path.Combine(entryDir, $".pagefind-{Guid.NewGuid():N}.tmp");
        try
        {
            PagefindDownloader.ExtractSingleBinary(archive, PagefindAssets.BinaryName(rid), temp);
            var binaryHash = Convert.ToHexStringLower(await HashFileAsync(temp, cancellationToken).ConfigureAwait(false));
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            File.Move(temp, binaryPath, overwrite: true);

            // entry.json is written last, so a partial acquisition is never a hit.
            var entryTemp = Path.Combine(entryDir, $".entry-{Guid.NewGuid():N}.tmp");
            await File.WriteAllTextAsync(entryTemp,
                JsonSerializer.Serialize(new CacheEntry(version, rid, assetName, archiveHash, binaryHash, policy.Trust.ToWire()), Json), cancellationToken).ConfigureAwait(false);
            File.Move(entryTemp, Path.Combine(entryDir, EntryFileName), overwrite: true);
        }
        finally
        {
            try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        var fresh = await TryUseCachedAsync(entryDir, binaryPath, cacheRoot, version, rid, assetName, policy, cancellationToken).ConfigureAwait(false)
            ?? throw new BevelPagefindException(Diagnostics.BinaryUnavailable, "The freshly cached Pagefind binary failed verification.");
        return Report(fresh, version, policy.Trust);
    }

    private async Task<Policy> DecidePolicyAsync(string version, string rid, string assetName, Uri assetUrl, string? sha, bool offline, bool allowUnverified, CancellationToken ct)
    {
        if (version == PagefindAssets.PinnedVersion)
        {
            // A7: the pinned version ignores sidecars; a supplied hash must equal the embedded one.
            var embedded = PagefindAssets.Pinned[rid].Sha256;
            if (sha is not null && !HashEquals(sha, embedded))
                throw new BevelPagefindException(Diagnostics.ChecksumMismatch,
                    $"The supplied SHA-256 does not match the hash embedded for pinned Pagefind {version} ({rid}).");
            return new Policy(PagefindTrust.Pinned, embedded);
        }

        if (sha is not null) return new Policy(PagefindTrust.SuppliedHash, sha.ToLowerInvariant());

        string? why;
        if (offline) why = "offline mode forbids fetching the publisher checksum";
        else
        {
            var (hash, reason) = await FetchPublisherChecksumAsync(assetUrl, assetName, ct).ConfigureAwait(false);
            if (hash is not null) return new Policy(PagefindTrust.PublisherChecksum, hash);
            why = reason;
        }

        var message = $"Pagefind {version} has no checksum to verify it against ({why}). Set BEVEL_PAGEFIND_SHA256 (or BevelPagefindOptions.Sha256) to the SHA-256 of {assetName}, " +
                      "or set BEVEL_PAGEFIND_ALLOW_UNVERIFIED=1 to run it unverified (not recommended).";
        if (!allowUnverified) throw new BevelPagefindException(Diagnostics.UnverifiedOverride, message);
        return new Policy(PagefindTrust.Unverified, null);
    }

    private async Task<(string? Hash, string Reason)> FetchPublisherChecksumAsync(Uri assetUrl, string assetName, CancellationToken ct)
    {
        try
        {
            var bytes = await _downloader.GetAsync(new Uri(assetUrl + ".sha256"), 4096, ct).ConfigureAwait(false);
            var text = System.Text.Encoding.UTF8.GetString(bytes);
            return ParseSidecar(text, assetName) is { } h ? (h, "") : (null, "the publisher's .sha256 file is malformed or names another file");
        }
        catch (BevelPagefindException e)
        {
            return (null, $"the publisher's .sha256 file could not be fetched: {e.Message}");
        }
    }

    /// <summary>Parses <c>&lt;hash&gt;  &lt;name&gt;</c> or <c>&lt;hash&gt; *&lt;name&gt;</c>; the name must equal the asset name.</summary>
    internal static string? ParseSidecar(string text, string assetName)
    {
        var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        if (line is null) return null;
        var split = line.IndexOfAny([' ', '\t']);
        if (split < 0) return null;
        var hash = line[..split];
        var name = line[split..].TrimStart(' ', '\t');
        if (name.StartsWith('*')) name = name[1..];
        if (!PagefindAssets.Sha256Pattern().IsMatch(hash) || !string.Equals(name, assetName, StringComparison.Ordinal)) return null;
        return hash.ToLowerInvariant();
    }

    private async Task<PagefindBinary?> TryUseCachedAsync(string entryDir, string binaryPath, string cacheRoot, string version, string rid, string assetName, Policy policy, CancellationToken ct)
    {
        var entryPath = Path.Combine(entryDir, EntryFileName);
        if (!File.Exists(entryPath) || !File.Exists(binaryPath)) return null;

        CacheEntry? entry;
        try { entry = JsonSerializer.Deserialize<CacheEntry>(await File.ReadAllTextAsync(entryPath, ct).ConfigureAwait(false), Json); }
        catch (JsonException) { return null; }
        if (entry is null || entry.Version != version || entry.Rid != rid || entry.AssetName != assetName
            || PagefindTrustExtensions.FromWire(entry.Trust) != policy.Trust
            || !PagefindAssets.Sha256Pattern().IsMatch(entry.ArchiveSha256 ?? "") || !PagefindAssets.Sha256Pattern().IsMatch(entry.BinarySha256 ?? ""))
            return null;
        if (policy.ExpectedArchiveSha256 is not null && !HashEquals(entry.ArchiveSha256, policy.ExpectedArchiveSha256)) return null;

        RequireTrustedPath(entryDir, binaryPath, cacheRoot);

        // Hash through the open handle; on Windows the same handle (FileShare.Read) stays open until the process has exited.
        var handle = new FileStream(binaryPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            var actual = await SHA256.HashDataAsync(handle, ct).ConfigureAwait(false);
            if (!HashEquals(Convert.ToHexStringLower(actual), entry.BinarySha256))
            {
                handle.Dispose();
                return null;
            }
        }
        catch
        {
            handle.Dispose();
            throw;
        }

        if (OperatingSystem.IsWindows()) return new PagefindBinary(binaryPath, version, policy.Trust, handle);
        handle.Dispose();
        return new PagefindBinary(binaryPath, version, policy.Trust);
    }

    private PagefindBinary Report(PagefindBinary binary, string version, PagefindTrust trust)
    {
        switch (trust)
        {
            case PagefindTrust.Pinned:
                Log(LogLevel.Information, Diagnostics.BinaryUnavailable, $"Using Pagefind {version} (pinned, SHA-256 verified).", plain: true);
                break;
            case PagefindTrust.SuppliedHash:
                Log(LogLevel.Information, Diagnostics.VersionMayBeIncompatible, $"Using Pagefind {version}, verified against the SHA-256 you supplied.");
                break;
            case PagefindTrust.PublisherChecksum:
                Log(LogLevel.Warning, Diagnostics.VersionMayBeIncompatible, $"Using Pagefind {version}, verified against the publisher checksum from the same release, not independently pinned.");
                break;
            default:
                Log(LogLevel.Error, Diagnostics.UnverifiedOverride, $"Using Pagefind {version} UNVERIFIED because BEVEL_PAGEFIND_ALLOW_UNVERIFIED is set. Nothing checked this binary.");
                Log(LogLevel.Error, Diagnostics.VersionMayBeIncompatible, $"Pagefind {version} is unverified and differs from the tested version ({PagefindAssets.PinnedVersion}).");
                break;
        }

        return binary;
    }

    private void RequireTrustedPath(string entryDir, string? binary, string cacheRoot)
    {
        string? violation;
        try
        {
            violation = OperatingSystem.IsWindows()
                ? WindowsPathPolicy.CheckReal(entryDir, cacheRoot, binary)
                : UnixPathTrust.Check(entryDir, binary);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            violation = $"its permissions could not be read ({e.Message})";
        }

        if (violation is not null)
            throw new BevelPagefindException(Diagnostics.BinaryUnavailable,
                $"The Pagefind cache path is not trusted: {violation}. Set BEVEL_PAGEFIND_CACHE to a directory only you can write to (for example under your home directory), " +
                "or BEVEL_PAGEFIND_PATH to a Pagefind binary you trust.");
    }

    private static void CreateDirectories(string entryDir)
    {
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(entryDir);
        else Directory.CreateDirectory(entryDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private async Task<IAsyncDisposable> AcquireLockAsync(string entryDir, CancellationToken ct)
    {
        var path = Path.Combine(entryDir, LockFileName);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(LockTimeout);
        var delay = 25;
        while (true)
        {
            try
            {
                var lockOptions = new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.ReadWrite, Share = FileShare.None };
                if (!OperatingSystem.IsWindows()) lockOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                return new FileStream(path, lockOptions);
            }
            catch (IOException)
            {
                try { await Task.Delay(delay, timeout.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    throw new BevelPagefindException(Diagnostics.BinaryUnavailable, $"Timed out waiting for another process to finish using the Pagefind cache lock '{path}'.");
                }

                delay = Math.Min(delay * 2, 500);
            }
        }
    }

    private static void DeleteEntry(string entryDir, string binaryPath)
    {
        try
        {
            File.Delete(Path.Combine(entryDir, EntryFileName));
            File.Delete(binaryPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new BevelPagefindException(Diagnostics.BinaryUnavailable, $"The cached Pagefind binary in '{entryDir}' is invalid and could not be removed: {e.Message}", e);
        }
    }

    private static async Task<byte[]> HashFileAsync(string path, CancellationToken ct)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false);
    }

    private static bool HashEquals(string? a, string? b) =>
        a is not null && b is not null && a.Length == 64 && b.Length == 64 && CryptographicOperations.FixedTimeEquals(Convert.FromHexString(a), Convert.FromHexString(b));

    private static BevelPagefindException Offline(string version) =>
        new(Diagnostics.BinaryUnavailable,
            $"Offline mode is on and no verified Pagefind {version} is cached. Run once online, or set BEVEL_PAGEFIND_PATH (or BevelPagefindOptions.BinaryPath) to a binary you trust.");

    private string? Setting(string name) => NullIfBlank(_env.Get(name));

    private bool? ParseBool(string name)
    {
        var v = Setting(name);
        if (v is null) return null;
        if (v is "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
        if (v is "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
        throw new BevelPagefindException(Diagnostics.InvalidOptions, $"{name} must be 1, 0, true or false (was '{v.ToString(CultureInfo.InvariantCulture)}').");
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void Log(LogLevel level, string code, string message, bool plain = false) =>
        _logger.Log(level, plain ? Diagnostics.StepEvent : Diagnostics.EventFor(code), "{Message}", plain ? message : Diagnostics.FormatAs(level == LogLevel.Error ? "error" : level == LogLevel.Warning ? "warning" : "info", code, message));
}
