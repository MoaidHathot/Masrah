using System.Buffers.Binary;
using System.IO.Compression;

namespace Masrah;

/// <summary>Lossless RGB or RGBA transport shared by iTerm2 and offline export.</summary>
public static class Png
{
    private static readonly uint[] Table = CrcTable();
    private static uint[] CrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            var v = i;
            for (var j = 0; j < 8; j++) v = (v >> 1) ^ ((v & 1) == 0 ? 0 : 0xedb88320u);
            table[i] = v;
        }
        return table;
    }
    private static void Chunk(Stream target, ReadOnlySpan<byte> name, ReadOnlySpan<byte> bytes)
    {
        Span<byte> n = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(n, bytes.Length);
        target.Write(n);
        target.Write(name);
        target.Write(bytes);
        var crc = uint.MaxValue;
        foreach (var b in name) crc = Table[(crc ^ b) & 255] ^ (crc >> 8);
        foreach (var b in bytes) crc = Table[(crc ^ b) & 255] ^ (crc >> 8);
        BinaryPrimitives.WriteUInt32BigEndian(n, ~crc);
        target.Write(n);
    }
    public static void Write(Stream target, RgbImage image)
    {
        target.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Span<byte> header = stackalloc byte[13];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header, image.Width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], image.Height);
        header[8] = 8;
        bool alpha = !image.Rgba.IsEmpty;
        header[9] = alpha ? (byte)6 : (byte)2;
        Chunk(target, "IHDR"u8, header);
        using var data = new MemoryStream();
        using (var deflate = new ZLibStream(data, CompressionLevel.Fastest, leaveOpen: true))
        {
            int stride = image.Width * (alpha ? 4 : 3);
            var pixels = alpha ? image.Rgba : image.Pixels;
            for (var i = 0; i < image.Height; i++)
            {
                deflate.WriteByte(0);
                deflate.Write(pixels.Slice(i * stride, stride));
            }
        }
        Chunk(target, "IDAT"u8, data.GetBuffer().AsSpan(0, (int)data.Length));
        Chunk(target, "IEND"u8, []);
    }
}
