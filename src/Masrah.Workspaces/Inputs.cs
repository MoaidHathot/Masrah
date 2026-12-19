using System.Globalization;
using System.Numerics;

namespace Masrah.Workspaces;

internal static class EditLine
{
    public static void Draw(Frame f, Rect line, TextField editor)
    {
        if (line.IsEmpty) return;
        var start = editor.FirstVisible(line.Width);
        var width = 0;
        var theme = f.Theme;
        f.Canvas.Fill(line, theme.Surface);
        for (var i = start; width < line.Width;)
        {
            var caret = i == editor.Cursor;
            var selected = i >= editor.SelectionStart && i < editor.SelectionStart + editor.SelectionLength;
            var glyph = i == editor.Text.Length ? " " : StringInfo.GetNextTextElement(editor.Text, i);
            var n = f.Canvas.Ascii ? 1 : DisplayText.Width(glyph);
            if (width + n > line.Width) break;
            f.Canvas.Text(line.X + width, line.Y, glyph, caret || selected ? theme.Background : theme.Text,
                background: caret ? theme.Primary : selected ? theme.Secondary : theme.Surface);
            if (i == editor.Text.Length) break;
            width += n;
            i += glyph.Length;
        }
    }
}

public sealed class NumberInput<T> : FormField<T, NumberInput<T>> where T : struct, INumber<T>, IMinMaxValue<T>
{
    private readonly TextField editor = new(96);
    private readonly T min, max, step;
    private bool editing, invalid;
    public NumberInput(string id, T min, T max, T step, T initial = default) : base(id, T.Clamp(initial, min, max))
    {
        if (!T.IsFinite(step) || step <= T.Zero || !T.IsFinite(min) || !T.IsFinite(max) || !T.IsFinite(initial))
            throw new ArgumentOutOfRangeException(nameof(step));
        (this.min, this.max, this.step) = (min, max, step);
    }
    public override bool Editing => editing;
    public override bool CapturesInput => editing;
    protected override T Normalize(T next) => T.IsFinite(next) ? T.Clamp(next, min, max) : throw new ArgumentOutOfRangeException(nameof(next));
    private void Increment(bool up)
    {
        try { Value = T.Clamp(up ? checked(Value + step) : checked(Value - step), min, max); }
        catch (OverflowException) { Value = up ? max : min; }
    }
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (!editing)
        {
            if (input is KeyInput { Key: ConsoleKey.UpArrow or ConsoleKey.RightArrow } or MouseInput { Kind: MouseKind.WheelUp }) { Increment(true); return true; }
            if (input is KeyInput { Key: ConsoleKey.DownArrow or ConsoleKey.LeftArrow } or MouseInput { Kind: MouseKind.WheelDown }) { Increment(false); return true; }
            if (Click(input) && input is MouseInput m && m.X >= context.Area.Right - 4) { Increment(m.X >= context.Area.Right - 2); return true; }
            if (!Activate(input) && input is not (PasteInput or KeyInput { IsText: true, Char: (>= '0' and <= '9') or '-' or '.' })) return false;
            editor.Set(Value.ToString(null, CultureInfo.InvariantCulture));
            editor.SelectAll();
            editing = true;
            if (Activate(input)) return true;
        }
        invalid = false;
        if (input is KeyInput { Key: ConsoleKey.Escape }) editing = false;
        else if (input is KeyInput { Key: ConsoleKey.Enter })
        {
            if (T.TryParse(editor.Text, CultureInfo.InvariantCulture, out var n) && T.IsFinite(n) && n >= min && n <= max)
            { Value = n; editing = false; }
            else invalid = true;
        }
        else if (input is KeyInput or PasteInput) ((IControlInput)editor).Handle(input, context);
        return true;
    }
    protected override void DrawField(Frame frame, Rect area)
    {
        var s = Register(frame, area);
        frame.Semantics?.Describe(Id, Role.SpinButton, Caption, actions: SemanticAction.Click | SemanticAction.Adjust);
        var (ink, paper) = Colors(frame, s);
        frame.Canvas.Fill(area, paper);
        if (editing)
        {
            EditLine.Draw(frame, area.Row(0), editor);
            if (invalid) frame.Canvas.Set(area.Right - 1, area.Y, '!', frame.Theme.Danger);
            return;
        }
        var (body, buttons) = area.SplitLeft(area.Width - 4);
        frame.Text(body, $"{Caption}: {Value.ToString(null, CultureInfo.InvariantCulture)}", ink);
        frame.Text(buttons, "-  +", frame.Theme.Primary);
    }
}

public sealed class Slider : FormField<double, Slider>
{
    private readonly double min, max, step;
    public Slider(string id, double min = 0, double max = 1, double step = .01, double initial = 0) : base(id, Math.Clamp(initial, min, max))
    {
        if (min >= max || step <= 0 || !double.IsFinite(max - min) || !double.IsFinite(step) || !double.IsFinite(initial))
            throw new ArgumentOutOfRangeException(nameof(step));
        (this.min, this.max, this.step) = (min, max, step);
    }
    public override bool CapturesPointer => true;
    protected override double Normalize(double next) => double.IsFinite(next) ? Math.Clamp(next, min, max) : min;
    internal static int Change(InputEvent input) => input switch
    {
        MouseInput { Kind: MouseKind.WheelUp } or KeyInput { Key: ConsoleKey.RightArrow or ConsoleKey.UpArrow } => 1,
        MouseInput { Kind: MouseKind.WheelDown } or KeyInput { Key: ConsoleKey.LeftArrow or ConsoleKey.DownArrow } => -1,
        KeyInput { Key: ConsoleKey.PageUp } => 10,
        KeyInput { Key: ConsoleKey.PageDown } => -10,
        _ => 0
    };
    private static Rect Rail(Rect area)
    {
        if (area.Width < 20) return area;
        var remaining = area.SplitLeft(Math.Min(14, area.Width / 3)).Right;
        return remaining.SplitLeft(remaining.Width - 8).Left;
    }
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (Change(input) is var n && n != 0) Value += n * step;
        else if (input is KeyInput { Key: ConsoleKey.Home }) Value = min;
        else if (input is KeyInput { Key: ConsoleKey.End }) Value = max;
        else if (input is MouseInput { Button: 0, Kind: MouseKind.Press or MouseKind.Move or MouseKind.Release } m)
        {
            var line = Rail(context.Area);
            var p = Math.Clamp((double)(m.X - line.X) / Math.Max(1, line.Width - 1), 0, 1);
            Value = p == 1 ? max : min + Math.Round(p * (max - min) / step) * step;
        }
        else return false;
        return true;
    }
    protected override void DrawField(Frame frame, Rect area)
    {
        var state = Register(frame, area.Row(0));
        frame.Semantics?.Describe(Id, Role.Slider, Caption, actions: SemanticAction.Click | SemanticAction.Adjust);
        var ink = Colors(frame, state).Ink;
        var line = Rail(area);
        if (line.X != area.X)
        {
            frame.Text(area.SplitLeft(line.X - area.X - 1).Left, Caption, ink);
            frame.Text(new(line.Right + 1, area.Y, 7, 1), Value.ToString("G4", CultureInfo.InvariantCulture), ink);
        }
        var point = (int)Math.Round((Value - min) / (max - min) * (line.Width - 1));
        frame.Canvas.HorizontalLine(line.X, area.Y, line.Width, frame.Theme.Muted);
        frame.Canvas.HorizontalLine(line.X, area.Y, point, frame.Theme.Primary, frame.Canvas.Ascii ? '=' : '━');
        frame.Canvas.Set(line.X + point, area.Y, frame.Canvas.Ascii ? 'O' : '●', ink);
    }
}

public sealed class RangeSlider(string id, double low = .2, double high = .8) : FormField<(double Low, double High), RangeSlider>(id, Check(low, high))
{
    private bool right;
    private static (double, double) Check(double low, double high) => low >= 0 && high <= 1 && low <= high ? (low, high) : throw new ArgumentOutOfRangeException(nameof(low));
    protected override (double Low, double High) Normalize((double Low, double High) next) => Check(next.Low, next.High);
    public override bool CapturesPointer => true;
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (input is KeyInput { Key: ConsoleKey.Spacebar or ConsoleKey.Enter }) { right = !right; return true; }
        double p;
        if (input is MouseInput { Button: 0, Kind: MouseKind.Press or MouseKind.Move or MouseKind.Release } m)
        {
            p = (m.X - context.Area.X) / (double)Math.Max(1, context.Area.Width - 1);
            if (Click(input)) right = p >= (Value.Low + Value.High) / 2;
        }
        else if (Slider.Change(input) is var n && n != 0) p = (right ? Value.High : Value.Low) + n * .01;
        else return false;
        Value = right ? (Value.Low, Math.Clamp(p, Value.Low, 1)) : (Math.Clamp(p, 0, Value.High), Value.High);
        return true;
    }
    protected override void DrawField(Frame frame, Rect area)
    {
        var state = Register(frame, area.Row(0));
        frame.Semantics?.Describe(Id, Role.Slider, Caption, actions: SemanticAction.Click | SemanticAction.Adjust);
        var a = area.X + (int)Math.Round((area.Width - 1) * Value.Low);
        var b = area.X + (int)Math.Round((area.Width - 1) * Value.High);
        frame.Canvas.HorizontalLine(area.X, area.Y, area.Width, frame.Theme.Muted);
        frame.Canvas.HorizontalLine(a, area.Y, b - a, frame.Theme.Primary, '=');
        frame.Canvas.Set(a, area.Y, '[', state.Focused && !right ? frame.Theme.Accent : frame.Theme.Text);
        frame.Canvas.Set(b, area.Y, ']', state.Focused && right ? frame.Theme.Accent : frame.Theme.Text);
    }
}
