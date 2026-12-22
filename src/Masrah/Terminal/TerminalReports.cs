using System.Globalization;

namespace Masrah;

public enum CapabilitySource { Unknown, Inferred, Reported, Configured, Unsupported }

public readonly record struct CellPixels(int Width, int Height)
{
    public bool IsValid => Width is >= 1 and <= 64 && Height is >= 1 and <= 128;

    public static bool TryParse(string? text, out CellPixels pixels)
    {
        pixels = default;
        var parts = text?.Split('x', 'X');
        if (parts is not { Length: 2 }
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var width)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var height))
            return false;
        pixels = new CellPixels(width, height);
        return pixels.IsValid;
    }
}

// Device attributes (Sixel support), cell size in pixels and the Sixel display mode.
public sealed class TerminalReports
{
    public const string SizeQuery = "\x1b[14t\x1b[16t";
    public const string Query = "\x1b[c" + SizeQuery + "\x1b[?80$p";
    public const string CapabilityQuery = "\x1b[>0q\x1b[?u\x1b[?2026$p\x1b[?2004$p\x1b[?1006$p";
    public const string GraphicsQuery = "\x1b_Gi=71938,a=q,t=d,f=24,s=1,v=1;AAAA\x1b\\";
    public const string PushKeyboard = "\x1b[>27u"; // disambiguate, report event types, all keys and associated text
    public const string PopKeyboard = "\x1b[<u";
    public string? TerminalName { get; private set; }
    public string? TerminalVersion { get; private set; }
    public bool? KittyGraphics { get; private set; }
    public int? KittyKeyboardFlags { get; private set; }
    public bool KeyboardEnabled { get; private set; }
    public TextSizingProbe? TextSizing { get; internal set; }
    public CapabilitySource KeyboardSource => KittyKeyboardFlags.HasValue ? CapabilitySource.Reported : CapabilitySource.Unknown;
    public CapabilitySource ImageSource(DisplayOptions options, ImageProtocol? active)
    {
        if (options.Image != "auto" || options.AutomaticImages == ImageProtocols.None || options.Ascii || options.Plain)
            return CapabilitySource.Configured;
        if (active == ImageProtocol.Kitty && KittyGraphics == true || active == ImageProtocol.Sixel && Sixel) return CapabilitySource.Reported;
        if (active != null) return CapabilitySource.Inferred;
        return DeviceAttributesReceived && !Sixel && (options.AutomaticImages == ImageProtocols.Sixel || KittyGraphics == false)
            ? CapabilitySource.Unsupported : CapabilitySource.Unknown;
    }
    private readonly Dictionary<int, int> modes = [];
    public int? Mode(int number) => modes.TryGetValue(number, out var value) ? value : null;
    public string EnableKeyboard()
    {
        if (KeyboardEnabled || !KittyKeyboardFlags.HasValue) return "";
        KeyboardEnabled = true;
        return PushKeyboard;
    }
    public string RestoreKeyboard()
    {
        if (!KeyboardEnabled) return "";
        KeyboardEnabled = false;
        return PopKeyboard;
    }

    internal void AcceptString(char type, string payload)
    {
        if (type == 'P' && payload.StartsWith(">|", StringComparison.Ordinal))
        {
            var text = DisplayText.Sanitize(payload[2..]).Trim();
            if (text.Length == 0) return;
            var split = text.AsSpan().IndexOfAny(' ', '(');
            var name = split < 0 ? text : text[..split];
            var version = split < 0 ? null : text[(split + 1)..].Trim(' ', ')');
            if (name != TerminalName || version != TerminalVersion) { TerminalName = name; TerminalVersion = version; Revision++; }
        }
        else if (type == '_' && payload.StartsWith("Gi=71938;", StringComparison.Ordinal))
        {
            var supported = payload == "Gi=71938;OK";
            if (KittyGraphics != supported) { KittyGraphics = supported; Revision++; }
        }
    }
    public bool Sixel { get; private set; }
    public bool DeviceAttributesReceived { get; private set; }
    public CellPixels? Pixels { get; private set; }
    public (int Width, int Height)? WindowPixels { get; private set; }
    public bool PixelsFresh { get; private set; }
    public bool? SixelDisplayMode { get; private set; }
    public int Revision { get; private set; }

    // The string is the CSI payload (without ESC [). Replies are consumed by
    // TerminalInput before any characters can become application shortcuts.
    public bool Accept(string payload)
    {
        if (TextSizing?.Accept(payload) == true) { Revision++; return true; }
        if (payload.StartsWith('?') && payload.EndsWith('u'))
        {
            if (int.TryParse(payload.AsSpan(1, payload.Length - 2), NumberStyles.None, CultureInfo.InvariantCulture, out var flags) && KittyKeyboardFlags != flags)
            { KittyKeyboardFlags = flags; Revision++; }
            return true;
        }
        if (payload.StartsWith('?') && payload.EndsWith("$y", StringComparison.Ordinal) &&
            Numbers(payload.AsSpan(1, payload.Length - 3), out var pair) && pair is [2026 or 1006 or 2004, >= 0 and <= 4])
        {
            if (Mode(pair[0]) != pair[1]) { modes[pair[0]] = pair[1]; Revision++; }
            return true;
        }
        if (payload.StartsWith('?') && payload.EndsWith('c'))
        {
            if (!Numbers(payload.AsSpan(1, payload.Length - 2), out var values) || values.Length < 1)
                return true;
            // Skip the terminal ID: the 4 in a VT132 response is not a feature.
            var sixel = values[0] >= 61 && values.Skip(1).Contains(4);
            if (!DeviceAttributesReceived || Sixel != sixel)
            {
                DeviceAttributesReceived = true;
                Sixel = sixel;
                Revision++;
            }
            return true;
        }
        if (payload.StartsWith("4;", StringComparison.Ordinal) && payload.EndsWith('t'))
        {
            if (Numbers(payload.AsSpan(0, payload.Length - 1), out var size) && size is [4, > 0, > 0] && WindowPixels != (size[2], size[1]))
            { WindowPixels = (size[2], size[1]); Revision++; }
            return true;
        }
        if (payload.StartsWith("6;", StringComparison.Ordinal) && payload.EndsWith('t'))
        {
            if (Numbers(payload.AsSpan(0, payload.Length - 1), out var values) && values.Length == 3)
            {
                var pixels = new CellPixels(values[2], values[1]);
                if (pixels.IsValid)
                {
                    if (Pixels != pixels || !PixelsFresh) Revision++;
                    Pixels = pixels;
                    PixelsFresh = true;
                }
            }
            return true;
        }
        if (payload.StartsWith("?80;", StringComparison.Ordinal) && payload.EndsWith("$y", StringComparison.Ordinal))
        {
            if (Numbers(payload.AsSpan(4, payload.Length - 6), out var values) && values.Length == 1)
            {
                bool? mode = values[0] switch { 1 or 3 => true, 2 or 4 => false, _ => null };
                if (mode.HasValue && SixelDisplayMode != mode) { SixelDisplayMode = mode; Revision++; }
            }
            return true;
        }
        // Other well-formed reports are never keyboard input either.
        return payload.EndsWith('c') || payload.EndsWith('t') || payload.EndsWith("$y", StringComparison.Ordinal);
    }

    public bool UseSixel(DisplayOptions options, bool ascii) => !ascii && !options.Ascii && !options.Plain &&
        (options.Image == "sixel" || (options.Image == "auto" && (options.AutomaticImages & ImageProtocols.Sixel) != 0 &&
            Sixel && (options.CellSize.HasValue || (Pixels.HasValue && PixelsFresh))));

    public void ExpectSizeReply()
    {
        PixelsFresh = false;
        WindowPixels = null;
        Revision++;
    }

    public CellPixels ImagePixels(DisplayOptions options) => options.CellSize ?? Pixels ?? new CellPixels(10, 20);

    public TerminalGeometry Geometry(int columns, int rows, DisplayOptions options) =>
        TerminalGeometry.Resolve(columns, rows, ImagePixels(options), options.CellSize == null && PixelsFresh ? WindowPixels : null);

    private static bool Numbers(ReadOnlySpan<char> text, out int[] values)
    {
        values = [];
        if (text.Length is 0 or > 192) return false;
        var fields = text.ToString().Split(';');
        if (fields.Length > 32) return false;
        var result = new int[fields.Length];
        for (var i = 0; i < fields.Length; i++)
            if (!int.TryParse(fields[i], NumberStyles.None, CultureInfo.InvariantCulture, out result[i])) return false;
        values = result;
        return true;
    }
}

// Deadlines stay on an absolute time grid. Render time and input polling do not
// accumulate into the next frame, and late frames never trigger a catch-up burst.
public sealed class FramePacer(int framesPerSecond)
{
    private readonly double interval = 1.0 / Math.Clamp(framesPerSecond, 1, 240);
    public double NextFrame { get; private set; }
    public bool IsDue(double now) => now >= NextFrame;

    public void Presented(double completedAt)
    {
        if (completedAt >= NextFrame)
            NextFrame += (Math.Floor((completedAt - NextFrame) / interval) + 1) * interval;
    }

    public int PollDelay(double now, bool animated) => animated
        ? Math.Clamp((int)Math.Ceiling((NextFrame - now) * 1000), 1, 8)
        : 24;
}
