using System.Formats.Tar;
using System.IO.Compression;

namespace Bevel.Pagefind.Internal;

/// <summary>
///     Allowlisted HTTPS download (A1, A2) and safe archive extraction (A3). Redirects are followed manually, at most five, and
///     every hop must be https on an exact allowlisted host; anything else fails closed with BEVEL111.
/// </summary>
internal sealed class PagefindDownloader(Func<HttpClient> clientFactory)
{
    public const long MaxDownloadBytes = 64L * 1024 * 1024;
    public const long MaxInflatedBytes = 256L * 1024 * 1024;
    public const long MaxEntryBytes = 200L * 1024 * 1024;
    public const int MaxRedirects = 5;

    internal static readonly string[] AllowedHosts = ["github.com", "release-assets.githubusercontent.com", "objects.githubusercontent.com"];

    private static readonly Lazy<HttpClient> SharedClient = new(() => new HttpClient(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = System.Net.DecompressionMethods.None,
        UseProxy = true,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectTimeout = TimeSpan.FromSeconds(30),
    })
    { Timeout = TimeSpan.FromMinutes(5) });

    /// <summary>Package-owned client; never resolved from DI, so app registrations cannot alter redirect behaviour.</summary>
    public static PagefindDownloader CreateDefault() => new(() => SharedClient.Value);

    internal static bool IsAllowed(Uri uri) =>
        uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo)
        && AllowedHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase);

    public async Task<byte[]> GetAsync(Uri url, long maxBytes, CancellationToken cancellationToken)
    {
        var client = clientFactory();
        var current = url;
        try
        {
            for (var hop = 0; ; hop++)
            {
                if (!IsAllowed(current)) throw Blocked(current);
                using var request = new HttpRequestMessage(HttpMethod.Get, current);
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

                if ((int)response.StatusCode is >= 300 and < 400)
                {
                    var location = response.Headers.Location ?? throw Fail($"'{current.Host}' redirected without a Location header.");
                    if (hop >= MaxRedirects) throw Fail($"Too many redirects (more than {MaxRedirects}) while downloading '{url}'.");
                    current = location.IsAbsoluteUri ? location : new Uri(current, location);
                    continue;
                }

                // A client that followed redirects itself must at least have ended on an allowed host.
                var final = response.RequestMessage?.RequestUri ?? current;
                if (!IsAllowed(final)) throw Blocked(final);
                if (final != current) throw Fail($"The HTTP client followed a redirect from '{current.Host}' on its own; refusing the response (redirects are validated hop by hop).");
                if (!response.IsSuccessStatusCode) throw Fail($"Downloading '{current}' failed with HTTP {(int)response.StatusCode}.");
                if (response.Content.Headers.ContentLength > maxBytes) throw Fail($"The download from '{current.Host}' is larger than the {maxBytes / (1024 * 1024)} MB limit.");

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                using var buffer = new MemoryStream();
                var chunk = new byte[81920];
                int read;
                while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    if (buffer.Length + read > maxBytes) throw Fail($"The download from '{current.Host}' is larger than the {maxBytes / (1024 * 1024)} MB limit.");
                    buffer.Write(chunk, 0, read);
                }

                return buffer.ToArray();
            }
        }
        catch (HttpRequestException e)
        {
            throw Fail($"Downloading '{url}' failed: {e.Message}", e);
        }
        catch (TaskCanceledException e) when (!cancellationToken.IsCancellationRequested)
        {
            throw Fail($"Downloading '{url}' timed out.", e);
        }
    }

    private static BevelPagefindException Blocked(Uri uri) =>
        Fail($"The download was redirected to '{uri.Scheme}://{uri.Host}', which is not an allowed host (https on {string.Join(", ", AllowedHosts)}). " +
             "Download Pagefind yourself and set BEVEL_PAGEFIND_PATH (or BevelPagefindOptions.BinaryPath).");

    private static BevelPagefindException Fail(string message, Exception? inner = null) => new(Diagnostics.BinaryUnavailable, message, inner);

    /// <summary>
    ///     Extracts the only entry of a <c>.tar.gz</c> to <paramref name="destination"/>. The entry must be a regular file named
    ///     <paramref name="expectedName"/> (one leading <c>./</c> allowed); the destination never comes from the archive.
    /// </summary>
    public static void ExtractSingleBinary(byte[] archive, string expectedName, string destination,
        long maxInflated = MaxInflatedBytes, long maxEntry = MaxEntryBytes)
    {
        try
        {
            using var input = new MemoryStream(archive, writable: false);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var capped = new CappedReadStream(gzip, maxInflated);
            using var tar = new TarReader(capped);

            var entry = tar.GetNextEntry(copyData: false) ?? throw Layout("the archive is empty");
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile))
                throw Layout($"the entry is a {entry.EntryType}, not a regular file");
            var name = entry.Name.StartsWith("./", StringComparison.Ordinal) ? entry.Name[2..] : entry.Name;
            if (!string.Equals(name, expectedName, StringComparison.Ordinal)) throw Layout($"the entry is named '{entry.Name}', expected '{expectedName}'");
            if (entry.Length > maxEntry) throw Layout("the entry is larger than the 200 MB limit");
            var data = entry.DataStream ?? throw Layout("the entry has no content");

            var outOptions = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows()) outOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            using (var output = new FileStream(destination, outOptions))
            {
                var chunk = new byte[81920];
                long total = 0;
                int read;
                while ((read = data.Read(chunk, 0, chunk.Length)) > 0)
                {
                    total += read;
                    if (total > maxEntry) throw Layout("the entry is larger than the 200 MB limit");
                    output.Write(chunk, 0, read);
                }
            }

            if (tar.GetNextEntry(copyData: false) is not null) throw Layout("the archive has more than one entry");
        }
        catch (InvalidDataException e)
        {
            TryDelete(destination);
            throw Layout(e.Message, e);
        }
        catch (EndOfStreamException e)
        {
            TryDelete(destination);
            throw Layout("the archive is truncated", e);
        }
        catch
        {
            TryDelete(destination);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static BevelPagefindException Layout(string detail, Exception? inner = null) =>
        new(Diagnostics.BinaryUnavailable, $"Unexpected archive layout: {detail}.", inner);

    private sealed class CappedReadStream(Stream inner, long limit) : Stream
    {
        private long _total;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));

        public override int Read(Span<byte> buffer) => Count(inner.Read(buffer));

        private int Count(int read)
        {
            _total += read;
            if (_total > limit) throw new InvalidDataException("the archive inflates past the size limit");
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
