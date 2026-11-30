using System.Buffers.Binary;
using System.IO;

namespace RAWSelectionAssistant.Services;

/// <summary>Seekable, top-down 24-bit BMP over RGB rows, for the synchronous WIC display adapter.</summary>
internal sealed class PackedRgb24RowStream : Stream
{
    private const int HeaderSize = 54;
    private readonly byte[] header = new byte[HeaderSize];
    private readonly int rowBytes, stride;
    private readonly long length;
    private readonly CancellationToken token;
    private byte[]? pixels;
    private Action<int, Memory<byte>>? fill;
    private long position;
    private int cachedRow = -1;

    public PackedRgb24RowStream(int width, int height, Action<int, Memory<byte>> fill, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentNullException.ThrowIfNull(fill);
        rowBytes = checked(width * 3);
        stride = checked(rowBytes + 3) & ~3;
        var payload = checked((uint)((long)stride * height));
        length = HeaderSize + (long)payload;
        pixels = new byte[stride];
        this.fill = fill;
        this.token = token;

        header[0] = (byte)'B'; header[1] = (byte)'M';
        U32(2, checked((uint)length)); U32(10, HeaderSize); U32(14, 40);
        U32(18, (uint)width); U32(22, unchecked((uint)-height));
        header[26] = 1; header[28] = 24;
        U32(34, payload);
        // A zero density makes WIC use the historical legacy-display 96 DPI.
        void U32(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(offset, 4), value);
    }

    public override bool CanRead => pixels is not null;
    public override bool CanSeek => CanRead;
    public override bool CanWrite => false;
    public override long Length { get { ThrowIfDisposed(); return length; } }
    public override long Position { get { ThrowIfDisposed(); return position; } set => Seek(value, SeekOrigin.Begin); }

    public override long Seek(long offset, SeekOrigin origin)
    {
        ThrowIfDisposed();
        var start = origin switch { SeekOrigin.Begin => 0, SeekOrigin.Current => position, SeekOrigin.End => length,
            _ => throw new ArgumentOutOfRangeException(nameof(origin)) };
        var next = checked(start + offset);
        if (next < 0) throw new IOException("Cannot seek before image data.");
        return position = next;
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
    public override int Read(Span<byte> buffer)
    {
        ThrowIfDisposed();
        token.ThrowIfCancellationRequested();
        var available = (int)Math.Clamp(length - position, 0, buffer.Length);
        var remaining = buffer[..available];
        if (position < HeaderSize && !remaining.IsEmpty)
        {
            var count = Math.Min(HeaderSize - (int)position, remaining.Length);
            header.AsSpan((int)position, count).CopyTo(remaining);
            position += count;
            remaining = remaining[count..];
        }
        while (!remaining.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var row = (int)((position - HeaderSize) / stride);
            var skip = (int)((position - HeaderSize) % stride);
            var data = pixels!;
            if (row != cachedRow)
            {
                fill!(row, data.AsMemory(0, rowBytes));
                for (var i = 0; i < rowBytes; i += 3) (data[i], data[i + 2]) = (data[i + 2], data[i]);
                cachedRow = row;
            }
            var count = Math.Min(stride - skip, remaining.Length);
            data.AsSpan(skip, count).CopyTo(remaining);
            position += count;
            remaining = remaining[count..];
        }
        return available;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(pixels is null, this);
    protected override void Dispose(bool disposing)
    {
        // The closed stream may remain referenced by WIC; it must not hold the master or processor.
        fill = null;
        pixels = null;
        base.Dispose(disposing);
    }
    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
