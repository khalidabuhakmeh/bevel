namespace Bevel.Pagefind.Internal;

/// <summary>How a Pagefind executable was trusted (security design A4–A6, A10).</summary>
internal enum PagefindTrust
{
    /// <summary>The caller supplied the path; nothing was verified (A10).</summary>
    UserSupplied,

    /// <summary>The archive matched the hash embedded in this package for the pinned version.</summary>
    Pinned,

    /// <summary>The archive matched a SHA-256 the user supplied.</summary>
    SuppliedHash,

    /// <summary>The archive matched the <c>.sha256</c> sidecar published with the same release (not independently pinned).</summary>
    PublisherChecksum,

    /// <summary>Nothing verified the archive; only allowed with <c>BEVEL_PAGEFIND_ALLOW_UNVERIFIED=1</c>.</summary>
    Unverified,
}

internal static class PagefindTrustExtensions
{
    public static string ToWire(this PagefindTrust trust) => trust switch
    {
        PagefindTrust.UserSupplied => "user-supplied",
        PagefindTrust.Pinned => "pinned",
        PagefindTrust.SuppliedHash => "supplied-hash",
        PagefindTrust.PublisherChecksum => "publisher-checksum",
        _ => "unverified",
    };

    public static PagefindTrust? FromWire(string? value) => value switch
    {
        "pinned" => PagefindTrust.Pinned,
        "supplied-hash" => PagefindTrust.SuppliedHash,
        "publisher-checksum" => PagefindTrust.PublisherChecksum,
        "unverified" => PagefindTrust.Unverified,
        _ => null,
    };
}

/// <summary>
///     A verified Pagefind executable. On Windows the lease holds a <c>FileShare.Read</c> handle on the file from re-hashing until
///     it is disposed, so the file cannot be written, renamed or deleted while the process runs. On Unix it holds nothing.
/// </summary>
internal sealed class PagefindBinary(string path, string? version, PagefindTrust trust, IDisposable? handle = null) : IAsyncDisposable
{
    private IDisposable? _handle = handle;

    public string Path { get; } = path;

    /// <summary>Effective Pagefind version; <c>null</c> for a user-supplied binary.</summary>
    public string? Version { get; } = version;

    public PagefindTrust Trust { get; } = trust;

    public ValueTask DisposeAsync()
    {
        Interlocked.Exchange(ref _handle, null)?.Dispose();
        return ValueTask.CompletedTask;
    }
}

/// <summary>Finds (or acquires) a Pagefind executable and verifies it before returning it.</summary>
internal interface IPagefindBinaryResolver
{
    /// <summary>Returns a lease on a verified Pagefind executable. Dispose it after the process has exited.</summary>
    ValueTask<PagefindBinary> ResolveAsync(CancellationToken cancellationToken);
}
