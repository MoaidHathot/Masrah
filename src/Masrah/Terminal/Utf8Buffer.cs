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
    public ReadOnlyMemory<byte> WrittenMemory => buffer.AsMemory(0, Length);
    public void Clear() => Length = 0;

    // Explicit tmux passthrough for a complete graphics packet, including its saved cursor.
    public void WrapTmux(int start)
    {
        var copy = ArrayPool<byte>.Shared.Rent(Length - start);
        try
        {
            var data = copy.AsSpan(0, Length - start);
            Written[start..].CopyTo(data);
            Length = start;
            Append("\x1bPtmux;"u8);
            while (data.IndexOf((byte)27) is int i && i >= 0)
            {
                Append(data[..(i + 1)]).Append('\x1b');
                data = data[(i + 1)..];
            }
            Append(data).Append("\x1b\\"u8);
        }
        finally { ArrayPool<byte>.Shared.Return(copy); }
    }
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
    public Utf8Buffer AppendBase64(ReadOnlySpan<byte> bytes)
    {
        // Raster transports are already writing ASCII to the terminal. Avoid
        // a second, UTF-16 copy of every frame or Kitty chunk.
        Base64.EncodeToUtf8(bytes, GetSpan(Base64.GetMaxEncodedToUtf8Length(bytes.Length)), out _, out int written);
        Length += written;
        return this;
    }
    public Utf8Buffer Append(int number)
    {
        Utf8Formatter.TryFormat(number, GetSpan(12), out var written);
        Length += written;
        return this;
    }
    // Fullscreen cells and ordinary console spans share the same palette and SGR codes.
    public void AppendColor(ColorMode mode, Rgb color, bool background)
    {
        switch (mode)
        {
            case ColorMode.TrueColor:
                AppendTrueColor(color, background);
                break;
            case ColorMode.Ansi256:
                Append(background ? "\x1b[48;5;"u8 : "\x1b[38;5;"u8).Append(AnsiWriter.Palette256(color)).Append('m');
                break;
            case ColorMode.Ansi16:
                var index = AnsiWriter.Palette16(color);
                Append("\x1b["u8).Append((background ? 40 : 30) + index % 8 + (index >= 8 ? 60 : 0)).Append('m');
                break;
        }
    }

    private void AppendTrueColor(Rgb color, bool background)
    {
        // At most ESC[48;2;255;255;255m. Reserve once for the entire sequence.
        var bytes = GetSpan(19);
        (background ? "\x1b[48;2;"u8 : "\x1b[38;2;"u8).CopyTo(bytes);
        var offset = Component(bytes, 7, color.R, (byte)';');
        offset = Component(bytes, offset, color.G, (byte)';');
        Length += Component(bytes, offset, color.B, (byte)'m');
    }
    // A channel has just 256 representations. The fourth byte stores the
    // digit count and is overwritten by the delimiter or subsequent channel.
    private static readonly byte[] Channels = CreateChannels();
    private static byte[] CreateChannels()
    {
        var table = new byte[256 * 4];
        for (var i = 0; i < 256; i++)
        {
            Utf8Formatter.TryFormat(i, table.AsSpan(4 * i, 3), out var written);
            table[4 * i + 3] = (byte)written;
        }
        return table;
    }
    private static int Component(Span<byte> bytes, int offset, byte value, byte suffix)
    {
        var entry = Channels.AsSpan(value * 4, 4);
        entry.CopyTo(bytes[offset..]);
        offset += entry[3];
        bytes[offset++] = suffix;
        return offset;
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
