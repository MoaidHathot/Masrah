using System.Globalization;
using System.Numerics;

namespace Masrah.Workspaces;

public sealed class ColorPicker(string id) : FormField<Rgb, ColorPicker>(id, Rgb.White)
{
    private int component;
    public bool Hsv { get; set; }
    public override int Height => 4;
    public override bool CapturesPointer => true;
    public string Hex => $"#{Value.R:X2}{Value.G:X2}{Value.B:X2}";
    public bool TryHex(string text)
    {
        var raw = text.AsSpan().Trim();
        if (raw.StartsWith("#")) raw = raw[1..];
        if (raw.Length != 6 || !int.TryParse(raw, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb)) return false;
        Value = Rgb.Hex(rgb);
        return true;
    }
    private static Vector3 ToHsv(Vector3 color)
    {
        var max = Math.Max(color.X, Math.Max(color.Y, color.Z));
        var delta = max - Math.Min(color.X, Math.Min(color.Y, color.Z));
        if (delta == 0) return new(0, 0, max);
        var h = max == color.X ? (color.Y - color.Z) / delta : max == color.Y ? 2 + (color.Z - color.X) / delta : 4 + (color.X - color.Y) / delta;
        return new((h + 6) % 6 / 6, delta / max, max);
    }
    public static Rgb FromHsv(float hue, float saturation, float brightness)
    {
        float Channel(float n)
        {
            var k = (n + (hue - MathF.Floor(hue)) * 6) % 6;
            return brightness * (1 - saturation * Math.Clamp(Math.Min(k, 4 - k), 0, 1));
        }
        return Rgb.FromVector(new(Channel(5), Channel(3), Channel(1)));
    }
    private Vector3 hsv;
    private Rgb? sampled;
    private Vector3 Channels()
    {
        if (!Hsv) return Value.ToVector();
        // Retain hue on gray and saturation on black while adjusting other sliders.
        if (sampled != Value) { hsv = ToHsv(Value.ToVector()); sampled = Value; }
        return hsv;
    }
    private Rgb Swatch(Vector3 channels) => Hsv ? FromHsv(channels.X, channels.Y, channels.Z) : Rgb.FromVector(channels);
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (input is PasteInput paste) return TryHex(paste.Text);
        if (input is KeyInput { Key: ConsoleKey.Enter or ConsoleKey.Spacebar }) { Hsv = !Hsv; return true; }
        if (input is KeyInput { Key: ConsoleKey.UpArrow or ConsoleKey.DownArrow } arrow)
        { component = (component + (arrow.Key == ConsoleKey.UpArrow ? 2 : 1)) % 3; return true; }
        var channels = Channels();
        if (input is MouseInput { Button: 0, Kind: MouseKind.Press or MouseKind.Move } m)
        {
            if (m.Y == context.Area.Y && Click(input)) { Hsv = !Hsv; return true; }
            if (Click(input)) component = Math.Clamp(m.Y - context.Area.Y - 1, 0, 2);
            channels[component] = Math.Clamp((m.X - context.Area.X - 2f) / Math.Max(1, context.Area.Width - 3), 0, 1);
        }
        else if (Slider.Change(input) is var n && n != 0) channels[component] = Math.Clamp(channels[component] + n / 255f, 0, 1);
        else return false;
        Value = Swatch(channels);
        if (Hsv) { hsv = channels; sampled = Value; }
        return true;
    }
    protected override void DrawField(Frame frame, Rect area)
    {
        var state = Register(frame, area);
        var mode = Hsv ? "HSV" : "RGB";
        frame.Canvas.Fill(area.Row(0), Value);
        frame.Text(area, $"{mode} {Hex} {Caption}", Value.Luminance > .5 ? Rgb.Black : Rgb.White);
        var current = Channels();
        for (var i = 0; i < Math.Min(3, area.Height - 1); i++)
        {
            var y = area.Y + i + 1;
            frame.Canvas.Set(area.X, y, mode[i], state.Focused && component == i ? frame.Theme.Primary : frame.Theme.Text);
            for (var x = 0; x < area.Width - 2; x++)
            {
                var sample = current;
                sample[i] = (float)x / Math.Max(1, area.Width - 3);
                var color = Swatch(sample);
                var mark = x == (int)Math.Round(current[i] * (area.Width - 3));
                frame.Canvas.Set(area.X + x + 2, y, mark ? '|' : ' ', color.Luminance > .5 ? Rgb.Black : Rgb.White, color);
            }
        }
    }
}

public sealed class DatePicker(string id, DateOnly initial) : FormField<DateOnly, DatePicker>(id, initial)
{
    public override int Height => 8;
    public override int Width => 21;
    private int Offset => (int)new DateOnly(Value.Year, Value.Month, 1).DayOfWeek;
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (Click(input) && input is MouseInput m)
        {
            var day = (m.Y - context.Area.Y - 2) * 7 + (m.X - context.Area.X) / 3 - Offset + 1;
            if (m.X < context.Area.X + 21 && day > 0 && day <= DateTime.DaysInMonth(Value.Year, Value.Month)) Value = new(Value.Year, Value.Month, day);
            return true;
        }
        if (input is not KeyInput key) return false;
        var days = key.Key switch
        {
            ConsoleKey.LeftArrow => -1,
            ConsoleKey.RightArrow => 1,
            ConsoleKey.UpArrow => -7,
            ConsoleKey.DownArrow => 7,
            ConsoleKey.Home => -(int)Value.DayOfWeek,
            ConsoleKey.End => 6 - (int)Value.DayOfWeek,
            ConsoleKey.PageDown or ConsoleKey.PageUp => 0,
            _ => int.MaxValue
        };
        if (days == int.MaxValue) return false;
        if (key.Key is ConsoleKey.PageUp or ConsoleKey.PageDown)
        {
            var months = (key.Key == ConsoleKey.PageDown ? 1 : -1) * (key.Shift ? 12 : 1);
            var next = (Value.Year - 1) * 12 + Value.Month - 1 + months;
            if (next is >= 0 and < 119988) Value = Value.AddMonths(months);
        }
        else Value = DateOnly.FromDayNumber(Math.Clamp(Value.DayNumber + days, 0, DateOnly.MaxValue.DayNumber));
        return true;
    }
    protected override void DrawField(Frame frame, Rect area)
    {
        var state = Register(frame, area);
        frame.Text(area, Value.ToString("MMMM yyyy", CultureInfo.InvariantCulture), Colors(frame, state).Ink);
        frame.Text(area.Row(1), " Su Mo Tu We Th Fr Sa", frame.Theme.Muted);
        var offset = Offset;
        for (var i = 1; i <= DateTime.DaysInMonth(Value.Year, Value.Month); i++)
        {
            var index = i - 1 + offset;
            var slot = new Rect(area.X + index % 7 * 3, area.Y + 2 + index / 7, 3, 1).Intersect(area);
            if (slot.IsEmpty) continue;
            var (ink, paper) = Colors(frame, state, i == Value.Day);
            frame.Canvas.Fill(slot, paper);
            frame.Text(slot, $"{i,3}", ink);
        }
    }
}

public sealed class TagInput(string id) : FormField<string[], TagInput>(id, [])
{
    private readonly TextField edit = new(512);
    public override bool Editing => true;
    protected override bool IsEmpty(string[] item) => item.Length == 0;
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (input is KeyInput { Key: ConsoleKey.Enter } or KeyInput { Char: ',' } or PasteInput)
        {
            var added = input is PasteInput paste ? paste.Text : "";
            Value = Value.Concat((edit.Text + DisplayText.Sanitize(added)).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            edit.Set("");
            return true;
        }
        if (input is KeyInput { Key: ConsoleKey.Backspace } && edit.IsEmpty && Value.Length > 0) { Value = Value[..^1]; return true; }
        return input is KeyInput && ((IControlInput)edit).Handle(input, context);
    }
    protected override void DrawField(Frame frame, Rect area)
    {
        var state = Register(frame, area.Row(0));
        var text = string.Join(" ", Value.Select(v => $"[{v}]"));
        var (labels, input) = area.SplitLeft(Math.Min(DisplayText.Width(text) + 1, area.Width - 5));
        frame.Text(labels, text, Colors(frame, state).Ink);
        if (state.Focused) EditLine.Draw(frame, input.Row(0), edit); else frame.Text(input, edit.Text);
    }
}
