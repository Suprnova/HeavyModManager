using Microsoft.Win32.SafeHandles;

namespace HeavyModManager.Core.Discs;

/// <summary>
/// A forward-only stream over part of a file, which other streams can read from at the same time.
/// </summary>
/// <param name="file">The open file.</param>
/// <param name="offset">Where the part starts.</param>
/// <param name="length">The size of the part in bytes.</param>
/// <param name="ownsFile">Whether to close the file with the stream.</param>
internal sealed class RangeStream(SafeFileHandle file, long offset, long length, bool ownsFile = false) : Stream
{
    private long read;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(Span<byte> buffer) =>
        Advance(RandomAccess.Read(file, buffer[..Limit(buffer.Length)], offset + read), buffer.Length);

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        Advance(await RandomAccess.ReadAsync(file, buffer[..Limit(buffer.Length)], offset + read, cancellationToken).ConfigureAwait(false), buffer.Length);

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && ownsFile)
            file.Dispose();

        base.Dispose(disposing);
    }

    private int Limit(int count) => (int)Math.Min(count, length - read);

    private int Advance(int count, int requested)
    {
        if (count is 0 && requested > 0 && read < length)
            throw new EndOfStreamException();

        read += count;
        return count;
    }
}
