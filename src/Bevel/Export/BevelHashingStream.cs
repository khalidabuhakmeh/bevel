using System.Security.Cryptography;

namespace Bevel;

/// <summary>
///     Write-only pass-through stream that feeds every byte written to a SHA-256 hash, so a staged page needs no second
///     read to be hashed. If anything seeks or truncates the stream the running hash no longer describes the file;
///     <see cref="IsReliable" /> turns false and the caller hashes the file instead. Does not own the inner stream.
/// </summary>
internal sealed class BevelHashingStream(Stream inner) : Stream
{
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private bool _tainted;

    /// <summary>Bytes passed through.</summary>
    public long BytesWritten { get; private set; }

    /// <summary>True when the hash covers exactly the bytes in <paramref name="length" />, in order.</summary>
    public bool IsReliable(long length) => !_tainted && BytesWritten == length;

    /// <summary>The lowercase hex SHA-256 of everything written. Call once.</summary>
    public string GetHashHex() => Convert.ToHexStringLower(_hash.GetHashAndReset());

    public override bool CanRead => false;
    public override bool CanSeek => inner.CanSeek;
    public override bool CanWrite => true;
    public override long Length => inner.Length;

    public override long Position
    {
        get => inner.Position;
        set
        {
            _tainted = true;
            inner.Position = value;
        }
    }

    public override void Flush() => inner.Flush();
    public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin)
    {
        _tainted = true;
        return inner.Seek(offset, origin);
    }

    public override void SetLength(long value)
    {
        _tainted = true;
        inner.SetLength(value);
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        inner.Write(buffer);
        _hash.AppendData(buffer);
        BytesWritten += buffer.Length;
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer,
        CancellationToken cancellationToken = default)
    {
        await inner.WriteAsync(buffer, cancellationToken);
        _hash.AppendData(buffer.Span);
        BytesWritten += buffer.Length;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _hash.Dispose();
        base.Dispose(disposing);
    }
}
