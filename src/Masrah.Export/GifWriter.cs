using System.Text;

namespace Masrah.Export;

/// <summary>Streaming GIF89a writer with a fixed 3/3/2 palette, independent frames and LZW compression.</summary>
public sealed class GifWriter : IDisposable
{
    private readonly BinaryWriter output;
    private readonly int width, height;
    private readonly Dictionary<int, int> table = new(4096);
    private readonly byte[] block = new byte[255];
    private int bits, pending, used;
    private bool disposed;

    public GifWriter(Stream stream, int width, int height, bool loop = true)
    {
        if (width is < 1 or > ushort.MaxValue || height is < 1 or > ushort.MaxValue) throw new ArgumentOutOfRangeException(nameof(width));
        this.width = width;
        this.height = height;
        output = new(stream, Encoding.ASCII, leaveOpen: true);
        output.Write("GIF89a"u8);
        output.Write((ushort)width);
        output.Write((ushort)height);
        output.Write(new byte[] { 0xf7, 0, 0 });
        for (var i = 0; i < 256; i++)
        {
            output.Write((byte)((i >> 5) * 255 / 7));
            output.Write((byte)(((i >> 2) & 7) * 255 / 7));
            output.Write((byte)((i & 3) * 85));
        }
        if (loop) output.Write("\x21\xff\x0bNETSCAPE2.0\x03\x01\0\0\0".Select(c => (byte)c).ToArray());
    }
    private void FlushBlock()
    {
        if (used == 0) return;
        output.Write((byte)used);
        output.Write(block, 0, used);
        used = 0;
    }
    private void Emit(int code, int length)
    {
        pending |= code << bits;
        bits += length;
        while (bits >= 8)
        {
            block[used++] = (byte)pending;
            pending >>= 8;
            bits -= 8;
            if (used == 255) FlushBlock();
        }
    }
    public void Write(RgbImage frame, TimeSpan delay)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (frame.Width != width || frame.Height != height) throw new ArgumentException("Frame does not match GIF dimensions.");
        output.Write(new byte[] { 0x21, 0xf9, 4, 4 });
        output.Write((ushort)Math.Clamp(Math.Round(delay.TotalMilliseconds / 10), 1, ushort.MaxValue));
        output.Write(new byte[] { 0, 0, 0x2c, 0, 0, 0, 0 });
        output.Write((ushort)width);
        output.Write((ushort)height);
        output.Write((byte)0);
        output.Write((byte)8);
        table.Clear();
        int size = 9, next = 258, prefix = -1;
        Emit(256, size);
        var data = frame.Pixels;
        for (var i = 0; i < data.Length; i += 3)
        {
            var symbol = (data[i] & 0xe0) | ((data[i + 1] >> 3) & 28) | (data[i + 2] >> 6);
            if (prefix < 0) { prefix = symbol; continue; }
            var key = (prefix << 8) | symbol;
            if (table.TryGetValue(key, out var code)) { prefix = code; continue; }
            Emit(prefix, size);
            // The decoder creates dictionary entries one symbol later than the encoder.
            if (next == 1 << size && size < 12) size++;
            if (next == 4096) { Emit(256, size); table.Clear(); size = 9; next = 258; }
            else table.Add(key, next++);
            prefix = symbol;
        }
        Emit(prefix, size);
        if (next == 1 << size && size < 12) size++;
        Emit(257, size);
        if (bits != 0) Emit(0, 8 - bits);
        FlushBlock();
        output.Write((byte)0);
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        output.Write((byte)0x3b);
        output.Dispose();
    }
}
