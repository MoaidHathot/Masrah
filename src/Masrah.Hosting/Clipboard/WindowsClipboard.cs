using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace Masrah.Clipboard;

internal static class WindowsClipboard
{
    private const uint Unicode = 13, Files = 15, Dib = 8, DibV5 = 17;
    [DllImport("user32.dll")] private static extern bool OpenClipboard(nint window);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("user32.dll")] private static extern bool EmptyClipboard();
    [DllImport("user32.dll")] private static extern nint GetClipboardData(uint format);
    [DllImport("user32.dll")] private static extern nint SetClipboardData(uint format, nint handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint CreateWindowEx(uint style, string cls, string title, uint flags, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint state);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [DllImport("kernel32.dll")] private static extern nuint GlobalSize(nint handle);
    [DllImport("kernel32.dll")] private static extern nint GlobalAlloc(uint flags, nuint size);
    [DllImport("kernel32.dll")] private static extern nint GlobalLock(nint handle);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(nint handle);
    [DllImport("kernel32.dll")] private static extern nint GlobalFree(nint handle);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern uint DragQueryFile(nint drop, uint index, StringBuilder? path, uint length);

    public static ClipboardContent Read(ClipboardFormats formats)
    {
        uint png = RegisterClipboardFormat("PNG"), mime = RegisterClipboardFormat("image/png");
        if (!OpenClipboard(0)) throw new IOException("Clipboard busy.");
        byte[]? bytes = null; uint type = 0;
        try
        {
            foreach (var format in new[] { png, mime, DibV5, Dib, Files, Unicode })
            {
                var kind = format switch { Unicode => ClipboardFormats.Text, Files => ClipboardFormats.Files, _ => ClipboardFormats.Image };
                if (format == 0 || !formats.HasFlag(kind)) continue;
                var handle = GetClipboardData(format);
                if (handle == 0) continue;
                if (format == Files)
                {
                    var paths = new List<string>();
                    uint count = Math.Min(256, DragQueryFile(handle, uint.MaxValue, null, 0));
                    for (uint i = 0; i < count; i++)
                    {
                        uint n = DragQueryFile(handle, i, null, 0);
                        if (n is 0 or > 32768) continue;
                        var path = new StringBuilder((int)n + 1);
                        if (DragQueryFile(handle, i, path, n + 1) == n) paths.Add(path.ToString());
                    }
                    return new(Files: paths);
                }
                var size = GlobalSize(handle);
                if (size == 0) continue;
                if (size > (nuint)(format is Dib or DibV5 ? 128 << 20 : ClipboardService.Limit)) throw new InvalidDataException("Clipboard content too large.");
                var address = GlobalLock(handle);
                if (address == 0) continue;
                try { bytes = new byte[(int)size]; Marshal.Copy(address, bytes, 0, bytes.Length); type = format; }
                finally { GlobalUnlock(handle); }
                break;
            }
        }
        finally { CloseClipboard(); }
        if (bytes == null) return new();
        if (type == Unicode) return new(DecodeText(bytes));
        if (type is Dib or DibV5) return ClipboardContent.FromImage(Bitmap(bytes));
        if (!ClipboardService.HasSignature(bytes)) throw new InvalidDataException("Invalid PNG clipboard data.");
        return new(Png: bytes);
    }
    internal static string DecodeText(ReadOnlySpan<byte> bytes)
    {
        int n = 0;
        while (n + 1 < bytes.Length && (bytes[n] != 0 || bytes[n + 1] != 0)) n += 2;
        return Encoding.Unicode.GetString(bytes[..n]);
    }
    internal static RgbImage Bitmap(ReadOnlySpan<byte> data)
    {
        static int Int(ReadOnlySpan<byte> src, int pos) => BinaryPrimitives.ReadInt32LittleEndian(src[pos..]);
        static InvalidDataException Invalid() => new("Invalid or unsupported clipboard bitmap.");
        if (data.Length < 40) throw Invalid();
        int header = Int(data, 0), w = Int(data, 4), signed = Int(data, 8), mode = Int(data, 16), colors = Int(data, 32);
        if (header is not (40 or 52 or 56 or 108 or 124) || header > data.Length || signed == int.MinValue ||
            w is < 1 or > 32768 || signed == 0 || Math.Abs(signed) > 32768 || (long)w * Math.Abs(signed) > 32_000_000 ||
            colors is < 0 or > 256 || mode is not (0 or 3)) throw Invalid();
        int height = Math.Abs(signed), bits = BinaryPrimitives.ReadUInt16LittleEndian(data[14..]);
        if (BinaryPrimitives.ReadUInt16LittleEndian(data[12..]) != 1 || bits is not (24 or 32)) throw Invalid();
        if (mode == 3 && (bits != 32 || data.Length < 52 || Int(data, 40) != 0xff0000 || Int(data, 44) != 0xff00 || Int(data, 48) != 255)) throw Invalid();
        int offset = header + colors * 4 + (mode == 3 && header == 40 ? 12 : 0), stride = (w * (bits / 8) + 3) & ~3;
        bool alpha = bits == 32 && header >= 56 && Int(data, 52) == unchecked((int)0xff000000);
        if (data.Length < offset + (long)stride * height) throw Invalid();
        byte[] pixels = new byte[w * height * 4];
        for (int y = 0; y < height; y++)
        {
            int src = offset + stride * (signed > 0 ? height - y - 1 : y);
            for (int x = 0, dst = y * w * 4; x < w; x++, src += bits / 8, dst += 4)
            {
                pixels[dst] = data[src + 2]; pixels[dst + 1] = data[src + 1]; pixels[dst + 2] = data[src];
                pixels[dst + 3] = alpha ? data[src + 3] : (byte)255;
            }
        }
        return RgbImage.FromRgba(w, height, pixels, default);
    }
    public static void Write(ClipboardContent content)
    {
        byte[] bytes; uint format;
        if (content.Png != null) { format = RegisterClipboardFormat("PNG"); bytes = content.Png; }
        else if (content.Files != null)
        {
            format = Files;
            var names = string.Join('\0', content.Files) + "\0\0";
            bytes = new byte[20 + names.Length * 2]; bytes[0] = 20; bytes[16] = 1;
            Encoding.Unicode.GetBytes(names, bytes.AsSpan(20));
        }
        else { format = Unicode; bytes = Encoding.Unicode.GetBytes(content.Text + "\0"); }
        if (format == 0) throw new IOException("Cannot register clipboard format.");
        var memory = GlobalAlloc(0x42, (nuint)bytes.Length);
        if (memory == 0) throw new IOException("Cannot allocate clipboard data.");
        var window = CreateWindowEx(0, "STATIC", "Masrah", 0, 0, 0, 0, 0, -3, 0, 0, 0);
        try
        {
            var target = GlobalLock(memory);
            if (target == 0) throw new IOException("Cannot lock clipboard data.");
            try { Marshal.Copy(bytes, 0, target, bytes.Length); } finally { GlobalUnlock(memory); }
            if (window == 0 || !OpenClipboard(window)) throw new IOException("Clipboard unavailable.");
            try
            {
                if (!EmptyClipboard() || SetClipboardData(format, memory) == 0) throw new IOException("Could not copy.");
                memory = 0; // ownership transferred
            }
            finally { CloseClipboard(); }
        }
        finally { if (memory != 0) GlobalFree(memory); if (window != 0) DestroyWindow(window); }
    }
}
