using System.Globalization;
using System.Text;

namespace Masrah;

public sealed partial class TerminalInput
{
    private static bool Number(string value, out int n) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n);
    private void DecodeEnhanced(string payload)
    {
        var final = payload[^1];
        var fields = payload[..^1].Split(';');
        if (fields.Length > 3) return;
        var keys = fields[0].Split(':');
        if (keys.Length > 3 || !Number(keys[0], out var code) || !Rune.IsValid(code)) return;
        var mods = fields.Length > 1 ? fields[1].Split(':') : [];
        int flags = 1, kind = 1;
        if (mods.Length > 2 || mods.Length > 0 && mods[0] != "" && !Number(mods[0], out flags) || flags is < 1 or > 256 ||
            mods.Length == 2 && (!Number(mods[1], out kind) || kind is < 1 or > 3)) return;
        var bits = (KeyFlags)(flags - 1);
        var modifiers = (bits.HasFlag(KeyFlags.Shift) ? ConsoleModifiers.Shift : 0) |
            (bits.HasFlag(KeyFlags.Control) ? ConsoleModifiers.Control : 0) | (bits.HasFlag(KeyFlags.Alt) ? ConsoleModifiers.Alt : 0);
        var key = final switch
        {
            'A' => ConsoleKey.UpArrow,
            'B' => ConsoleKey.DownArrow,
            'C' => ConsoleKey.RightArrow,
            'D' => ConsoleKey.LeftArrow,
            'H' => ConsoleKey.Home,
            'F' => ConsoleKey.End,
            'P' => ConsoleKey.F1,
            'Q' => ConsoleKey.F2,
            'R' => ConsoleKey.F3,
            'S' => ConsoleKey.F4,
            '~' => code switch
            {
                2 => ConsoleKey.Insert,
                3 => ConsoleKey.Delete,
                5 => ConsoleKey.PageUp,
                6 => ConsoleKey.PageDown,
                11 or 12 or 13 or 14 or 15 => ConsoleKey.F1 + code - 11,
                >= 17 and <= 21 => ConsoleKey.F6 + code - 17,
                23 => ConsoleKey.F11,
                24 => ConsoleKey.F12,
                _ => ConsoleKey.None
            },
            'u' => Functional(code),
            _ => ConsoleKey.None
        };
        if (final != 'u' && key == ConsoleKey.None) return;
        if (key == ConsoleKey.None && keys.Length == 3 && Number(keys[2], out var physical)) key = Functional(physical);
        string? text = null;
        if (fields.Length == 3 && fields[2].Length > 0)
        {
            var b = new StringBuilder();
            foreach (var n in fields[2].Split(':'))
            {
                if (!Number(n, out var scalar) || !Rune.TryCreate(scalar, out var r) || Rune.IsControl(r)) return;
                b.Append(r.ToString());
            }
            text = b.ToString();
        }
        else if (final == 'u' && code >= 32 && code != 127 && code is not (>= 57344 and <= 63743) && !Rune.IsControl(new Rune(code)))
        {
            var glyph = code;
            if (bits.HasFlag(KeyFlags.Shift))
            {
                if (keys.Length > 1 && keys[1].Length > 0)
                {
                    if (!Number(keys[1], out glyph) || !Rune.IsValid(glyph) || Rune.IsControl(new Rune(glyph))) return;
                }
                else if (code is >= 97 and <= 122) glyph -= 32;
            }
            text = char.ConvertFromUtf32(glyph);
        }
        var ch = text is { Length: 1 } ? text[0] : key switch { ConsoleKey.Enter => '\r', ConsoleKey.Tab => '\t', ConsoleKey.Escape => '\x1b', ConsoleKey.Backspace => '\b', _ => '\0' };
        events.Enqueue(new KeyInput(key, ch, modifiers)
        {
            Kind = (KeyEventKind)(kind - 1),
            Flags = bits,
            Enhanced = true,
            CodePoint = final == 'u' ? code : 0,
            AssociatedText = kind == 3 ? null : text
        });
    }
    private static ConsoleKey Functional(int cp) => cp switch
    {
        >= 97 and <= 122 => ConsoleKey.A + cp - 97,
        >= 65 and <= 90 => ConsoleKey.A + cp - 65,
        >= 48 and <= 57 => ConsoleKey.D0 + cp - 48,
        32 => ConsoleKey.Spacebar,
        27 or 57344 => ConsoleKey.Escape,
        13 or 57345 => ConsoleKey.Enter,
        9 or 57346 => ConsoleKey.Tab,
        127 or 57347 => ConsoleKey.Backspace,
        57348 => ConsoleKey.Insert,
        57349 => ConsoleKey.Delete,
        57350 => ConsoleKey.LeftArrow,
        57351 => ConsoleKey.RightArrow,
        57352 => ConsoleKey.UpArrow,
        57353 => ConsoleKey.DownArrow,
        57354 => ConsoleKey.PageUp,
        57355 => ConsoleKey.PageDown,
        57356 => ConsoleKey.Home,
        57357 => ConsoleKey.End,
        >= 57364 and <= 57387 => ConsoleKey.F1 + cp - 57364,
        >= 57399 and <= 57408 => ConsoleKey.NumPad0 + cp - 57399,
        57414 => ConsoleKey.Enter,
        _ => ConsoleKey.None
    };
}

public sealed partial class FrameInput
{
    private HashSet<ConsoleKey>? heldKeys;
    private List<KeyInput>? keyEvents;
    public IReadOnlyList<KeyInput> KeyEvents => keyEvents ?? (IReadOnlyList<KeyInput>)Array.Empty<KeyInput>();
    public bool IsDown(ConsoleKey key) => heldKeys?.Contains(key) == true;
    public bool Released(ConsoleKey key)
    {
        if (keyEvents != null) foreach (var e in keyEvents) if (e.Kind == KeyEventKind.Release && e.Key == key) return true;
        return false;
    }
    internal bool TrackKey(KeyInput key)
    {
        (keyEvents ??= []).Add(key);
        if (key.Kind == KeyEventKind.Release) { heldKeys?.Remove(key.Key); return true; }
        if (key.Enhanced && key.Key != ConsoleKey.None) (heldKeys ??= []).Add(key.Key);
        return false;
    }
}

public sealed partial class Stage
{
    public Stage WithKeyboard(bool enhanced = true) { options = options with { EnhancedKeyboard = enhanced }; return this; }
}
