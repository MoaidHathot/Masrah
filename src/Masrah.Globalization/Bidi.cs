using System.Runtime.InteropServices;

namespace Masrah.Globalization;

/// <summary>Logical uses the same sanitized grapheme order as a host without ICU.</summary>
public enum Direction { Auto, LeftToRight, RightToLeft, Logical }

/// <summary>For non-shaping terminals. Keep logical strings in controls and reorder only at final presentation.</summary>
public static partial class Bidi
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint Open();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Close(nint handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Set(nint handle, nint input, int length, byte level, nint embedding, ref int error);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Write(nint handle, nint output, int capacity, ushort options, ref int error);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Shape(nint input, int length, nint output, int capacity, uint options, ref int error);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Index(nint handle, int logical, ref int error);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate byte Level(nint handle, int logical);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Mirror(int codePoint);
    private sealed record Api(Open Open, Close Close, Set Set, Write Write, Shape Shape, Index Index, Level Level, Mirror Mirror);
    private static readonly Lazy<Api?> Icu = new(Load);
    public static bool Available => Icu.Value != null;

    private static Api? Load()
    {
        if (OperatingSystem.IsBrowser()) return null;
        IEnumerable<string> names = OperatingSystem.IsWindows() ? [Path.Combine(Environment.SystemDirectory, "icu.dll")]
            : OperatingSystem.IsMacOS() ? ["/usr/lib/libicucore.A.dylib"]
            : Enumerable.Range(60, 40).Reverse().Select(v => $"libicuuc.so.{v}").Prepend("libicuuc.so");
        foreach (var name in names)
        {
            if (!NativeLibrary.TryLoad(name, typeof(Bidi).Assembly, DllImportSearchPath.System32 | DllImportSearchPath.SafeDirectories, out var lib)) continue;
            // Distribution builds often suffix exported ICU symbols with a major version.
            foreach (var suffix in Enumerable.Range(60, 40).Reverse().Select(v => $"_{v}").Prepend(""))
            {
                T? Get<T>(string symbol) where T : Delegate => NativeLibrary.TryGetExport(lib, symbol + suffix, out var p)
                    ? Marshal.GetDelegateForFunctionPointer<T>(p) : null;
                if (Get<Open>("ubidi_open") is { } open && Get<Close>("ubidi_close") is { } close &&
                    Get<Set>("ubidi_setPara") is { } set && Get<Write>("ubidi_writeReordered") is { } write && Get<Shape>("u_shapeArabic") is { } shape &&
                    Get<Index>("ubidi_getVisualIndex") is { } index && Get<Level>("ubidi_getLevelAt") is { } level && Get<Mirror>("u_charMirror") is { } mirror)
                    return new(open, close, set, write, shape, index, level, mirror); // keep the module loaded for the delegates' lifetime
            }
            NativeLibrary.Free(lib);
        }
        return null;
    }

    public static string Visual(string text, Direction direction = Direction.Auto, bool shapeArabic = true)
    {
        var clean = DisplayText.Sanitize(text);
        if (clean.Length == 0 || direction == Direction.Logical || Icu.Value is not { } api) return clean;
        var capacity = checked(clean.Length * 2 + 2);
        var memory = Marshal.AllocHGlobal(checked(capacity * 6));
        nint bidi = 0;
        try
        {
            var source = memory;
            var shaped = memory + capacity * 2;
            var output = shaped + capacity * 2;
            Marshal.Copy(clean.ToCharArray(), 0, source, clean.Length);
            int error = 0, length = clean.Length;
            if (shapeArabic)
            {
                length = api.Shape(source, length, shaped, capacity, 8, ref error); // U_SHAPE_LETTERS_SHAPE, logical order
                if (error > 0) return clean;
                source = shaped;
            }
            bidi = api.Open();
            if (bidi == 0) return clean;
            byte level = direction switch { Direction.LeftToRight => 0, Direction.RightToLeft => 1, _ => 0xfe };
            api.Set(bidi, source, length, level, 0, ref error);
            if (error > 0) return clean;
            var written = api.Write(bidi, output, capacity, 1 | 2 | 8, ref error); // combining marks, mirroring, remove bidi controls
            return error > 0 ? clean : Marshal.PtrToStringUni(output, written)!;
        }
        finally
        {
            if (bidi != 0) api.Close(bidi);
            Marshal.FreeHGlobal(memory);
        }
    }
    public static void Rtl(this Frame frame, Rect row, string text, Rgb? color = null)
    {
        var visual = Visual(text, Direction.RightToLeft);
        frame.Text(row.SplitLeft(row.Width - DisplayText.Width(visual)).Right, visual, color);
    }
}
