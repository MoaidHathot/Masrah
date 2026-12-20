using System.Globalization;

namespace Masrah.Workspaces;

/// <summary>A soft-wrapped text editor. Styling callbacks receive logical UTF-16 offsets;
/// visual wrapping never changes document text, selections or undo history.</summary>
public sealed class RichTextEditor(string id, int capacity = 131072) : Control(id)
{
    public TextField Buffer { get; } = new(capacity, multiline: true);
    public Func<string, int, Rgb?>? Highlight { get; set; }
    public override int Height => 14;
    public override bool Editing => true;
    public override bool CapturesPointer => true;
    public int FirstRow { get; private set; }
    private readonly List<(int Start, int End)> lines = [];
    private string? indexed;
    private int width;
    private bool ascii, follow = true;

    private void Reflow(int columns, bool plain)
    {
        var text = Buffer.Text;
        if (ReferenceEquals(text, indexed) && columns == width && plain == ascii) return;
        (indexed, width, ascii) = (text, columns, plain);
        lines.Clear();
        int start = 0, col = 0;
        for (var i = 0; i < text.Length;)
        {
            if (text[i] == '\n') { lines.Add((start, i)); start = ++i; col = 0; continue; }
            var length = StringInfo.GetNextTextElementLength(text.AsSpan(i));
            var cells = ascii || length == 1 && text[i] < 128 ? 1 : DisplayText.GraphemeWidth(text.Substring(i, length));
            if (col != 0 && col + cells > columns) { lines.Add((start, i)); start = i; col = 0; }
            col += cells;
            i += length;
        }
        if (col >= columns && col > 0) { lines.Add((start, text.Length)); start = text.Length; }
        lines.Add((start, text.Length));
        follow = true;
    }
    private int Current()
    {
        var lo = 0;
        var hi = lines.Count;
        while (lo + 1 < hi)
        {
            var mid = (lo + hi) / 2;
            if (lines[mid].Start <= Buffer.Cursor) lo = mid; else hi = mid;
        }
        return lo;
    }
    private void Place(int row, int x, bool extend)
    {
        var (start, end) = lines[Math.Clamp(row, 0, lines.Count - 1)];
        var i = start;
        while (i < end)
        {
            var glyph = StringInfo.GetNextTextElement(Buffer.Text, i);
            x -= ascii ? 1 : DisplayText.Width(glyph);
            if (x < 0) break;
            i += glyph.Length;
        }
        if (extend) Buffer.SelectTo(i); else Buffer.MoveTo(i);
        follow = true;
    }
    public override bool Handle(InputEvent input, ControlContext context)
    {
        var area = context.Area;
        Reflow(area.Width, context.StrictAscii);
        if (input is MouseInput { Kind: MouseKind.WheelDown or MouseKind.WheelUp } wheel)
        {
            FirstRow = Math.Clamp(FirstRow + (wheel.Kind == MouseKind.WheelDown ? 3 : -3), 0, Math.Max(0, lines.Count - area.Height));
            follow = false;
            return true;
        }
        if (input is MouseInput { Button: 0, Kind: MouseKind.Press or MouseKind.Move } m)
        {
            Place(FirstRow + m.Y - area.Y, m.X - area.X, m.Kind == MouseKind.Move || m.Modifiers.HasFlag(ConsoleModifiers.Shift));
            return true;
        }
        if (input is KeyInput { Key: ConsoleKey.UpArrow or ConsoleKey.DownArrow or ConsoleKey.PageUp or ConsoleKey.PageDown } key)
        {
            var current = Current();
            var col = Buffer.Text[lines[current].Start..Buffer.Cursor];
            var delta = key.Key is ConsoleKey.UpArrow or ConsoleKey.PageUp ? -1 : 1;
            if (key.Key is ConsoleKey.PageDown or ConsoleKey.PageUp) delta *= area.Height;
            Place(current + delta, ascii ? StringInfo.ParseCombiningCharacters(col).Length : DisplayText.Width(col), key.Shift);
            return true;
        }
        follow = true;
        return input is KeyInput or PasteInput && ((IControlInput)Buffer).Handle(input, context);
    }
    public override void Draw(Frame frame, Rect area)
    {
        if (area.IsEmpty) return;
        var state = Register(frame, area);
        frame.Semantics?.Describe(Id, Role.TextBox, Id, actions: SemanticAction.Click | SemanticAction.Edit | SemanticAction.Focus, value: Buffer.Text);
        Reflow(area.Width, frame.Canvas.StrictAscii);
        var row = Current();
        if (follow) FirstRow = Math.Clamp(FirstRow, Math.Max(0, row + 1 - area.Height), row);
        FirstRow = Math.Min(FirstRow, Math.Max(0, lines.Count - area.Height));
        var theme = Palette ?? frame.Theme;
        frame.Canvas.Fill(area, theme.Panel);
        for (var y = 0; y < area.Height && y + FirstRow < lines.Count; y++)
        {
            var (start, end) = lines[FirstRow + y];
            var x = area.X;
            for (var i = start; i < end && x < area.Right;)
            {
                var glyph = StringInfo.GetNextTextElement(Buffer.Text, i);
                var selected = i >= Buffer.SelectionStart && i < Buffer.SelectionStart + Buffer.SelectionLength;
                var inverse = state.Focused && (selected || Buffer.Cursor == i);
                x += frame.Canvas.Text(x, area.Y + y, glyph, inverse ? theme.Background : Highlight?.Invoke(Buffer.Text, i) ?? theme.Text,
                    maxWidth: area.Right - x, background: inverse ? theme.Primary : theme.Panel);
                i += glyph.Length;
            }
            if (state.Focused && row == FirstRow + y && Buffer.Cursor == end && x < area.Right)
                frame.Canvas.Set(x, area.Y + y, ' ', theme.Background, theme.Primary);
        }
    }
}
