using System.Buffers;
using System.Buffers.Text;
using System.Text;

namespace Masrah;

// Strings are only needed by the snapshot/compatibility API. The interactive
// path writes the same reused byte buffer straight to the output stream.
internal sealed class Utf8Buffer(int capacity, bool pooled = false) : IBufferWriter<byte>, IDisposable
{
    // Short-lived encoders may rent their scratch space. Live ANSI writers own
    // their arrays and never need disposal. Don't pool unusually large packets.
    private const int MaxPooled = 1024 * 1024;
    private byte[] buffer = Allocate(capacity, pooled);
    private static byte[] Allocate(int size, bool rent) => rent && size <= MaxPooled
        ? ArrayPool<byte>.Shared.Rent(size) : GC.AllocateUninitializedArray<byte>(size);

    public void Dispose()
    {
        if (pooled && buffer.Length is > 0 and <= MaxPooled) ArrayPool<byte>.Shared.Return(buffer);
        buffer = [];
        Length = 0;
    }
    public int Length { get; private set; }
    public ReadOnlySpan<byte> Written => buffer.AsSpan(0, Length);
    public void Clear() => Length = 0;
    public void Advance(int count) => Length += count;
    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        Ensure(Math.Max(1, sizeHint));
        return buffer.AsMemory(Length);
    }
    public Span<byte> GetSpan(int sizeHint = 0)
    {
        Ensure(Math.Max(1, sizeHint));
        return buffer.AsSpan(Length);
    }
    private void Ensure(int needed)
    {
        if (needed > buffer.Length - Length) Grow(needed);
    }
    private void Grow(int needed)
    {
        // Leave space for the trailing terminal controls after a large packet;
        // an exact-fit allocation would immediately grow again on the next byte.
        var next = Allocate(checked(buffer.Length + Math.Max(needed, buffer.Length)), pooled);
        Written.CopyTo(next);
        if (pooled && buffer.Length <= MaxPooled) ArrayPool<byte>.Shared.Return(buffer);
        buffer = next;
    }
    public Utf8Buffer Append(ReadOnlySpan<byte> bytes)
    {
        bytes.CopyTo(GetSpan(bytes.Length));
        Length += bytes.Length;
        return this;
    }
    public Utf8Buffer Append(int number)
    {
        Utf8Formatter.TryFormat(number, GetSpan(12), out var written);
        Length += written;
        return this;
    }
    public void AppendColor(Rgb color, bool background)
    {
        // At most ESC[48;2;255;255;255m. Reserve once for the entire sequence.
        var bytes = GetSpan(19);
        (background ? "\x1b[48;2;"u8 : "\x1b[38;2;"u8).CopyTo(bytes);
        var offset = 7;
        Utf8Formatter.TryFormat(color.R, bytes[offset..], out var written);
        offset += written;
        bytes[offset++] = (byte)';';
        Utf8Formatter.TryFormat(color.G, bytes[offset..], out written);
        offset += written;
        bytes[offset++] = (byte)';';
        Utf8Formatter.TryFormat(color.B, bytes[offset..], out written);
        offset += written;
        bytes[offset++] = (byte)'m';
        Length += offset;
    }
    public Utf8Buffer Append(char glyph)
    {
        Ensure(3);
        if (glyph <= 127) buffer[Length++] = (byte)glyph;
        else Length += (Rune.TryCreate(glyph, out var rune) ? rune : Rune.ReplacementChar).EncodeToUtf8(buffer.AsSpan(Length));
        return this;
    }
    public Utf8Buffer Append(string value)
    {
        Length += Encoding.UTF8.GetBytes(value, GetSpan(Encoding.UTF8.GetMaxByteCount(value.Length)));
        return this;
    }
    public override string ToString() => Encoding.UTF8.GetString(Written);
}
