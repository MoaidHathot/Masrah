using System.Globalization;
using System.Text;

namespace Masrah;

/// <summary>Persistent edit state. Offsets are UTF-16 indices on text element boundaries.</summary>
public sealed class TextField : IControlInput
{
    private readonly record struct Edit(string Text, int Cursor, int Anchor);
    private readonly List<Edit> undo = [], redo = [];
    private readonly int maxLength;
    private int[]? boundaries;
    private int anchor, top;
    private char highSurrogate;

    public TextField(int maxLength = 2048) : this(maxLength, false) { }
    public TextField(int maxLength, bool multiline)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxLength);
        this.maxLength = maxLength;
        Multiline = multiline;
    }

    public bool Multiline { get; }
    /// <summary>Keep literal tabs in document buffers. The host supplies tab-stop measurement.</summary>
    public bool PreserveTabs { get; init; }
    /// <summary>Translate a key before built-in editing. Return null to leave it to the parent.</summary>
    public Func<KeyInput, KeyInput?>? KeyMap { get; init; }
    public bool Masked { get; init; }
    public string Text { get; private set; } = "";
    public int Cursor { get; private set; }
    public double ChangedAt { get; private set; } = double.NegativeInfinity;
    public bool IsEmpty => Text.Length == 0;
    public int SelectionStart => Math.Min(anchor, Cursor);
    public int SelectionLength => Math.Abs(anchor - Cursor);
    bool IControlInput.Editing => true;
    bool IControlInput.CapturesPointer => true;
    bool IControlInput.Sensitive => Masked;

    public void Set(string? value, double now = 0)
    {
        highSurrogate = default;
        undo.Clear();
        redo.Clear();
        top = 0;
        Assign(Limit(Clean(value ?? ""), maxLength));
        Cursor = anchor = Text.Length;
        ChangedAt = now;
    }

    public void Insert(string value, double now)
    {
        highSurrogate = default;
        var clean = Limit(Clean(value), maxLength - Text.Length + SelectionLength);
        if (clean.Length != 0) Replace(SelectionStart, SelectionLength, clean, now);
    }

    private void Assign(string value)
    {
        Text = value;
        // ASCII is by far the most common case. Cache the expensive map only on edits.
        boundaries = value.AsSpan().ContainsAnyExceptInRange('\0', '\x7f') ? StringInfo.ParseCombiningCharacters(value) : null;
    }

    private static string Limit(string value, int room)
    {
        if (value.Length <= room) return value;
        var end = 0;
        while (end < room)
        {
            var next = end + StringInfo.GetNextTextElementLength(value.AsSpan(end));
            if (next > room) break;
            end = next;
        }
        return value[..end];
    }

    private void Save(List<Edit> history)
    {
        if (Masked) return;
        if (history.Count == 32) history.RemoveAt(0);
        history.Add(new(Text, Cursor, anchor));
    }

    private void Restore(List<Edit> history, List<Edit> other, double now)
    {
        if (history.Count == 0) return;
        Save(other);
        var edit = history[^1];
        history.RemoveAt(history.Count - 1);
        Assign(edit.Text);
        (Cursor, anchor, ChangedAt) = (edit.Cursor, edit.Anchor, now);
    }

    private void Replace(int start, int length, string replacement, double now)
    {
        if (length == 0 && replacement.Length == 0) return;
        Save(undo);
        redo.Clear();
        Assign(string.Concat(Text.AsSpan(0, start), replacement, Text.AsSpan(start + length)));
        var end = start + replacement.Length;
        MoveTo(end);
        if (Cursor < end) MoveTo(Next(Cursor)); // a combining mark joined the inserted text
        ChangedAt = now;
    }

    private bool DeleteTo(int end, double now)
    {
        if (SelectionLength != 0) Replace(SelectionStart, SelectionLength, "", now);
        else Replace(Math.Min(Cursor, end), Math.Abs(Cursor - end), "", now);
        return true;
    }

    public bool Handle(KeyInput key, double now)
    {
        if (key.Kind == KeyEventKind.Release) return false;
        if (KeyMap is { } map)
        {
            if (map(key) is not { } mapped || mapped.Kind == KeyEventKind.Release) return false;
            key = mapped;
        }
        if (key.IsText && key.AssociatedText is { } text) { Insert(text, now); return true; }
        // Console.ReadKey delivers a supplementary character in two key events.
        // Only publish the complete scalar, including at the length limit.
        var high = highSurrogate;
        highSurrogate = default;
        if (key.IsText && char.IsSurrogate(key.Char))
        {
            if (char.IsHighSurrogate(key.Char)) highSurrogate = key.Char;
            else if (high != 0) Insert(new string([high, key.Char]), now);
            return true;
        }
        switch (key.Key)
        {
            case ConsoleKey.A when key.Control: SelectAll(); return true;
            case ConsoleKey.E when key.Control: MoveTo(Text.Length); return true;
            case ConsoleKey.Z when key.Control && !key.Shift: Restore(undo, redo, now); return true;
            case ConsoleKey.Z or ConsoleKey.Y when key.Control: Restore(redo, undo, now); return true;
            case ConsoleKey.Backspace when key.Control || key.Alt:
            case ConsoleKey.W when key.Control: return DeleteTo(Word(-1), now);
            case ConsoleKey.Backspace: return DeleteTo(Boundary(Cursor - 1), now);
            case ConsoleKey.Delete: return DeleteTo(key.Control ? Word(1) : Next(Cursor), now);
            case ConsoleKey.U when key.Control: return DeleteTo(0, now);
            case ConsoleKey.K when key.Control: return DeleteTo(Text.Length, now);
            case ConsoleKey.Enter when Multiline && !key.Control: Insert("\n", now); return true;
            case ConsoleKey.UpArrow or ConsoleKey.DownArrow when Multiline:
                Vertical(key.Key == ConsoleKey.UpArrow, key.Shift); return true;
            case ConsoleKey.LeftArrow:
                Move(!key.Shift && SelectionLength > 0 ? SelectionStart : key.Control ? Word(-1) : Cursor - 1, key.Shift);
                return true;
            case ConsoleKey.RightArrow:
                Move(!key.Shift && SelectionLength > 0 ? SelectionStart + SelectionLength : key.Control ? Word(1) : Next(Cursor), key.Shift);
                return true;
            case ConsoleKey.Home: Move(key.Control ? 0 : LineStart(Cursor), key.Shift); return true;
            case ConsoleKey.End: Move(key.Control ? Text.Length : LineEnd(Cursor), key.Shift); return true;
        }
        if (!key.IsText) return false;
        Insert(key.Char.ToString(), now);
        return true;
    }

    bool IControlInput.Handle(InputEvent input, ControlContext context)
    {
        switch (input)
        {
            case KeyInput key: return Handle(key, context.Seconds);
            case PasteInput paste: Insert(paste.Text, context.Seconds); return true;
            case MouseInput { Kind: MouseKind.Press, Button: 0 } m:
                Move(Column(context.Index, m.X - context.Area.X - 2, context.StrictAscii), m.Modifiers.HasFlag(ConsoleModifiers.Shift));
                return true;
            case MouseInput { Kind: MouseKind.Move, Button: 0 } m:
                var index = context.Hit ? context.Index : Multiline && m.Y < context.Area.Y ? 0 : LineStart(Cursor);
                Move(Column(index, m.X - context.Area.X - 2, context.StrictAscii), true);
                return true;
            default: return false;
        }
    }

    public void SelectAll() { anchor = 0; Cursor = Text.Length; }
    public void MoveTo(int column) => Move(column, false);
    public void SelectTo(int column) => Move(column, true);
    public void MoveToColumn(int start, int column) => MoveTo(Column(start, column, false));
    public int FirstVisible(int width) => VisibleStart(width, false);

    private int Boundary(int index)
    {
        index = Math.Clamp(index, 0, Text.Length);
        if (boundaries is null || index == Text.Length) return index;
        var i = Array.BinarySearch(boundaries, index);
        return i < 0 ? boundaries[~i - 1] : index;
    }

    private int Next(int index) => index == Text.Length ? index : index +
        (boundaries is null ? 1 : StringInfo.GetNextTextElementLength(Text.AsSpan(index)));
    private int LineStart(int i) => !Multiline || i == 0 ? 0 : Text.LastIndexOf('\n', i - 1) + 1;
    private int LineEnd(int i)
    {
        var end = Multiline ? Text.IndexOf('\n', i) : -1;
        return end < 0 ? Text.Length : end;
    }

    private void Move(int index, bool extend)
    {
        Cursor = Boundary(index);
        if (!extend) anchor = Cursor;
    }

    private int Word(int direction)
    {
        var i = Cursor;
        if (direction < 0)
        {
            while (i > 0 && char.IsWhiteSpace(Text[i - 1])) i--;
            while (i > 0 && !char.IsWhiteSpace(Text[i - 1])) i--;
        }
        else
        {
            while (i < Text.Length && char.IsWhiteSpace(Text[i])) i++;
            while (i < Text.Length && !char.IsWhiteSpace(Text[i])) i++;
            if (Boundary(i) < i) i = Next(Boundary(i));
        }
        return Boundary(i);
    }

    private void Vertical(bool up, bool extend)
    {
        var start = LineStart(Cursor);
        var target = up ? LineStart(Math.Max(0, start - 1)) : Math.Min(Text.Length, LineEnd(Cursor) + 1);
        if (target == start || !up && LineEnd(Cursor) == Text.Length) return;
        var col = 0;
        for (var i = start; i < Cursor; i = Next(i)) col += Width(i, Next(i), false);
        Move(Column(target, col, false), extend);
    }

    private int Width(int i, int next, bool ascii) => Masked || ascii || boundaries is null
        ? 1 : DisplayText.GraphemeWidth(Text.AsSpan(i, next - i));

    private int Column(int start, int column, bool ascii)
    {
        var i = Boundary(start);
        while (i < Text.Length && Text[i] != '\n')
        {
            var next = Next(i);
            column -= Width(i, next, ascii);
            if (column < 0) break;
            i = next;
        }
        return i;
    }

    private int VisibleStart(int width, bool ascii)
    {
        var start = Cursor;
        var first = LineStart(start);
        if (boundaries is null) return Math.Max(first, Cursor - Math.Max(0, width - 1));
        // Leave room for the whole grapheme under the block cursor, not just its leading cell.
        if (Cursor < Text.Length && Width(Cursor, Next(Cursor), ascii) == 2) width--;
        while (start > first)
        {
            var prev = Boundary(start - 1);
            width -= Width(prev, start, ascii);
            if (width < 1) break;
            start = prev;
        }
        return start;
    }

    // Render only visible text elements. Mask at source, including the glyph under the cursor.
    internal void Draw(Canvas c, Rect box, string id, Theme theme, double time, bool focused, bool enabled)
    {
        var lines = Math.Max(1, box.Height - 2);
        var width = Math.Max(0, box.Width - 4);
        var current = LineStart(Cursor);
        top = LineStart(Math.Min(top, current));
        var first = current;
        for (var i = 1; i < lines && first > top; i++) first = LineStart(first - 1);
        top = Math.Max(top, first);
        var line = top;
        if (enabled && Multiline) c.Register(box, id, Text.Length); // empty lines below the last text row
        for (var row = 0; row < lines; row++)
        {
            var y = box.Y + 1 + row;
            var start = line == current ? VisibleStart(width, c.StrictAscii) : line;
            if (enabled)
            {
                var hit = Multiline ? new Rect(box.X, y, box.Width, 1) : new Rect(box.X, box.Y - 1, box.Width, 4);
                c.Register(hit, id, start);
            }
            if (start > line) c.Set(box.X + 1, y, c.Ascii ? '<' : '‹', theme.Muted);
            var cursor = focused && (time - ChangedAt < 0.6 || (int)(time * 2.2) % 2 == 0);
            var x = 0;
            for (var i = start; x < width; i = Next(i))
            {
                var selected = focused && i >= SelectionStart && i < SelectionStart + SelectionLength;
                var inverse = selected || cursor && i == Cursor;
                var fg = inverse ? theme.Background : enabled ? theme.Text : theme.Muted;
                Rgb? bg = inverse ? theme.Primary : null;
                var px = box.X + 2 + x;
                if (i == Text.Length || Text[i] == '\n')
                {
                    // In an empty field, invert the placeholder rather than erasing
                    // its first glyph. Preserve both cells of a wide grapheme.
                    if (inverse && IsEmpty && c.Visible(px, y))
                    {
                        var lineCells = c.Row(y);
                        lineCells[px] = lineCells[px] with { Foreground = fg, Background = theme.Primary };
                        if (px + 1 < lineCells.Length && lineCells[px + 1].IsContinuation)
                            lineCells[px + 1] = lineCells[px + 1] with { Foreground = fg, Background = theme.Primary };
                    }
                    else if (inverse) c.Set(px, y, ' ', fg, bg);
                    break;
                }
                var next = Next(i);
                var cells = Width(i, next, c.StrictAscii);
                if (x + cells > width) break;
                if (Masked) c.Set(px, y, c.Ascii ? '*' : '•', fg, bg);
                else if (next == i + 1) c.SetTextGlyph(px, y, Text[i], fg, bg);
                else c.Text(px, y, Text[i..next], fg, maxWidth: cells, background: bg);
                x += cells;
            }
            var end = LineEnd(line);
            if (end == Text.Length) break;
            line = end + 1;
        }
    }

    private string Clean(string value)
    {
        if (DisplayText.IsSimple(value)) return value;
        var builder = new StringBuilder(Math.Min(value.Length, maxLength));
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (Multiline && ch is '\r' or '\n')
            {
                if (ch == '\r' && i + 1 < value.Length && value[i + 1] == '\n') i++;
                builder.Append('\n');
            }
            else if (ch == '\t' && PreserveTabs) builder.Append(ch);
            else if (ch is '\r' or '\n' or '\t')
            {
                if (builder.Length > 0 && builder[^1] != ' ') builder.Append(' ');
            }
            else if (char.IsSurrogate(ch))
            {
                if (char.IsSurrogatePair(value, i)) builder.Append(ch).Append(value[++i]);
            }
            else if (!DisplayText.IsControl(ch)) builder.Append(ch);
        }
        return builder.ToString();
    }
}
