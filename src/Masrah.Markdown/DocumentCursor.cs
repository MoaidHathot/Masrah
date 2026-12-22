namespace Masrah.Markdown;

/// <summary>A view over a shared buffer. Selection and cursor positions belong to this view.</summary>
public sealed class DocumentCursor : IDisposable
{
    private readonly TextBuffer document;
    private int anchor;
    private char high;
    private readonly Dictionary<TextSnapshot, (int Cursor, int Anchor)> carets = [];
    public DocumentCursor(TextBuffer document)
    {
        this.document = document;
        document.Changed += Changed;
    }
    public int Cursor { get; private set; }
    public int SelectionStart => Math.Min(anchor, Cursor);
    public int SelectionLength => Math.Abs(anchor - Cursor);
    public void Dispose() => document.Changed -= Changed;
    private void Changed(BufferChange change)
    {
        if (carets.Count > 128) carets.Remove(carets.Keys.First());
        carets[change.Before] = (Cursor, anchor);
        if (carets.TryGetValue(change.After, out var state)) (Cursor, anchor) = state;
        else
        {
            Cursor = change.After.Boundary(change.Map(Cursor), true);
            anchor = change.After.Boundary(change.Map(anchor), true);
        }
    }
    public void MoveTo(int offset) => anchor = Cursor = document.Snapshot.Boundary(offset);
    public void SelectTo(int offset) => Cursor = document.Snapshot.Boundary(offset);
    internal static string Clean(string value)
    {
        var normalized = value.ReplaceLineEndings("\n");
        if (!normalized.Any(ch => ch is not ('\t' or '\n') && (DisplayText.IsControl(ch) || char.IsSurrogate(ch) || ch == Cell.Continuation))) return normalized;
        var result = new System.Text.StringBuilder(normalized.Length);
        for (int i = 0; i < normalized.Length; i++)
        {
            var ch = normalized[i];
            if (char.IsSurrogatePair(normalized, i)) result.Append(ch).Append(normalized[++i]);
            else if (ch is '\t' or '\n' || !DisplayText.IsControl(ch) && !char.IsSurrogate(ch) && ch != Cell.Continuation) result.Append(ch);
        }
        return result.ToString();
    }
    public bool Insert(string value)
    {
        high = default;
        if (value.Length > document.Capacity - document.Length + SelectionLength && !value.Contains('\r')) return false;
        var clean = Clean(value);
        if (clean.Length > document.Capacity - document.Length + SelectionLength) return false;
        if (clean.Length > 0) document.Replace(SelectionStart, SelectionLength, clean);
        return true;
    }
    private int Word(bool right)
    {
        var source = document.Snapshot; int index = Cursor;
        if (right)
        {
            while (index < source.Length && char.IsWhiteSpace(source[index])) index++;
            while (index < source.Length && !char.IsWhiteSpace(source[index])) index++;
        }
        else
        {
            while (index > 0 && char.IsWhiteSpace(source[index - 1])) index--;
            while (index > 0 && !char.IsWhiteSpace(source[index - 1])) index--;
        }
        return source.Boundary(index, right);
    }
    public bool Handle(KeyInput key)
    {
        if (key.Kind == KeyEventKind.Release) return false;
        var source = document.Snapshot;
        int prev() => source.Boundary(Cursor - 1);
        int next() => source.Boundary(Cursor + 1, true);
        bool move(int to) { if (key.Shift) SelectTo(to); else MoveTo(to); return true; }
        bool delete(int to)
        {
            int start = SelectionLength > 0 ? SelectionStart : Math.Min(Cursor, to);
            int length = SelectionLength > 0 ? SelectionLength : Math.Abs(Cursor - to);
            if (length > 0) document.Delete(start, length);
            return true;
        }
        char pending = high; high = default;
        if (key.IsText && key.AssociatedText != null) return Insert(key.AssociatedText);
        switch (key.Key)
        {
            case ConsoleKey.A when key.Control: anchor = 0; Cursor = source.Length; return true;
            case ConsoleKey.E when key.Control: MoveTo(source.Length); return true;
            case ConsoleKey.Z when key.Control && !key.Shift: document.Undo(); return true;
            case ConsoleKey.Z or ConsoleKey.Y when key.Control: document.Redo(); return true;
            case ConsoleKey.W when key.Control: return delete(Word(false));
            case ConsoleKey.Backspace: return delete(key.Alt || key.Control ? Word(false) : prev());
            case ConsoleKey.Delete: return delete(key.Control ? Word(true) : next());
            case ConsoleKey.LeftArrow: return move(!key.Shift && SelectionLength > 0 ? SelectionStart : key.Control ? Word(false) : prev());
            case ConsoleKey.RightArrow: return move(!key.Shift && SelectionLength > 0 ? SelectionStart + SelectionLength : key.Control ? Word(true) : next());
            case ConsoleKey.Home: return move(key.Control ? 0 : source.LineStart(source.LineAt(Cursor)));
            case ConsoleKey.End: return move(key.Control ? source.Length : source.LineEnd(source.LineAt(Cursor)));
            case ConsoleKey.Enter: return Insert("\n");
            case ConsoleKey.Tab: return Insert("\t");
        }
        if (!key.IsText) return false;
        if (char.IsHighSurrogate(key.Char)) { high = key.Char; return true; }
        if (char.IsLowSurrogate(key.Char)) return pending == 0 || Insert(new string([pending, key.Char]));
        return Insert(key.Char.ToString());
    }
}
