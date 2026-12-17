using System.Buffers;
using System.Buffers.Text;
using System.Text;

namespace Masrah;

// Strings are only needed by the snapshot/compatibility API. The interactive
// path writes the same reused byte buffer straight to the output stream.
internal sealed class Utf8Buffer(int capacity) : IBufferWriter<byte>
{
    private byte[] buffer = new byte[capacity];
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
        if (needed > buffer.Length - Length)
            Array.Resize(ref buffer, Math.Max(Length + needed, buffer.Length * 2));
    }
    public Utf8Buffer Append(int number)
    {
        Utf8Formatter.TryFormat(number, GetSpan(12), out var written);
        Length += written;
        return this;
    }
    public Utf8Buffer Append(char glyph)
    {
        Ensure(3);
        if (glyph <= 127) buffer[Length++] = (byte)glyph;
        else Length += Encoding.UTF8.GetBytes([glyph], buffer.AsSpan(Length));
        return this;
    }
    public Utf8Buffer Append(string value)
    {
        Length += Encoding.UTF8.GetBytes(value, GetSpan(Encoding.UTF8.GetMaxByteCount(value.Length)));
        return this;
    }
    public override string ToString() => Encoding.UTF8.GetString(Written);
}
