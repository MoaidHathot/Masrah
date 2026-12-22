using System.Globalization;

namespace Masrah.Markdown;

/// <summary>A visible piece of one source line. Line numbers are one-based, including on continuations.</summary>
public readonly record struct SourcePiece(int Number, string Text, bool Continuation);

/// <summary>Wrap only the visible part of a source pane. Keep the line mapping for pointer
/// events and reuse the measured pieces until the window changes.</summary>
public sealed class SourceWindow
{
    private readonly SourceLines lines;
    private readonly string spaces;
    private readonly Func<string, int> width;
    private readonly SourceSyntax syntax;
    private readonly record struct Fragment(int Line, int Start, int End);
    private readonly List<Fragment> visible = [];
    private readonly List<SourcePiece> pieces = [];
    private (int Active, int Columns, int Height, int Caret) previous;
    private readonly Dictionary<int, SourceSyntax.Paint[]> colors = [];
    private Theme? palette;
    public int Digits { get; private set; }

    public SourceWindow(string source, int tabSize = 4, Func<string, int>? width = null)
        : this(new TextSnapshot(source.ReplaceLineEndings("\n")), tabSize, width) { }
    public SourceWindow(TextSnapshot source, int tabSize = 4, Func<string, int>? width = null)
    {
        lines = new(source);
        spaces = new(' ', Math.Clamp(tabSize, 1, 16));
        this.width = width ?? DisplayText.GraphemeWidth;
        syntax = new(lines);
        Digits = Math.Max(3, lines.Length.ToString(CultureInfo.InvariantCulture).Length);
    }

    internal void Rebind(BufferChange change)
    {
        syntax.Invalidate(change.Before.LineAt(change.Offset));
        lines.Reset(change.After); previous = default; colors.Clear();
        Digits = Math.Max(3, lines.Length.ToString(CultureInfo.InvariantCulture).Length);
    }
    internal int LineAt(int index) => lines.Source.LineAt(index);
    internal int StartOf(int line) => lines.Source.LineStart(Math.Clamp(line, 0, lines.Length - 1));
    internal int EndOf(int line) => lines.Source.LineEnd(line);
    private int Cells(string text, int at, int length) => text[at] == '\t' ? spaces.Length :
        length == 1 && text[at] is >= ' ' and <= '~' ? 1 : width(text.Substring(at, length));

    private IEnumerable<Fragment> Wrap(int line, int columns)
    {
        var text = lines[line];
        int start = 0, used = 0;
        for (int i = 0; i < text.Length;)
        {
            int n = StringInfo.GetNextTextElementLength(text.AsSpan(i));
            int cells = Cells(text, i, n);
            if (used + cells > columns && used > 0)
            {
                yield return new(line, start, i);
                start = i; used = 0;
            }
            used += cells;
            i += n;
        }
        yield return new(line, start, text.Length);
    }

    /// <summary>Borrowed until the next call. Reserve at most two rows above the active line.</summary>
    public IReadOnlyList<SourcePiece> Measure(int active, int columns, int height) => Measure(active, columns, height, -1);

    private IReadOnlyList<SourcePiece> Measure(int active, int columns, int height, int caret)
    {
        active = Math.Clamp(active, 1, lines.Length);
        if (previous == (active, columns, height, caret)) return pieces;
        previous = (active, columns, height, caret);
        pieces.Clear(); visible.Clear();
        if (columns <= 0 || height <= 0) return pieces;
        int context = Math.Min(caret < 0 ? 2 : height / 3, height - 1);
        for (int i = active - 2; i >= 0 && visible.Count < context; i--)
        {
            int available = context - visible.Count;
            var preceding = caret < 0 ? Wrap(i, columns).Take(1) : Wrap(i, columns).TakeLast(available);
            visible.InsertRange(0, preceding);
        }
        bool following = caret < 0;
        for (int i = active - 1; i < lines.Length && visible.Count < height; i++)
        {
            foreach (var part in Wrap(i, columns))
            {
                if (!following && (caret < StartOf(i) + part.End || part.End == lines[i].Length)) following = true;
                visible.Add(part);
                if (!following && visible.Count > context) visible.RemoveAt(0);
                if (visible.Count == height) break;
            }
        }
        foreach (var part in visible)
            pieces.Add(new(part.Line + 1, DisplayText.Sanitize(lines[part.Line][part.Start..part.End].Replace("\t", spaces)), part.Start > 0));
        return pieces;
    }

    private int Position(Fragment part, int col)
    {
        int i = part.Start;
        var text = lines[part.Line];
        while (i < part.End && col > 0)
        {
            int length = StringInfo.GetNextTextElementLength(text.AsSpan(i));
            if ((col -= Cells(text, i, length)) < 0) break;
            i += length;
        }
        return StartOf(part.Line) + i;
    }

    internal int Hit(int row, int col) => visible.Count == 0 ? 0 : Position(visible[Math.Clamp(row, 0, visible.Count - 1)], col);

    internal int Vertical(int cursor, int delta, int columns, ref int? preferred)
    {
        int line = LineAt(cursor);
        var parts = Wrap(line, columns).ToList();
        int offset = StartOf(line);
        int i = parts.FindLastIndex(p => offset + p.Start <= cursor);
        int col = 0;
        for (int at = parts[i].Start; at < cursor - offset;)
        {
            int n = StringInfo.GetNextTextElementLength(lines[line].AsSpan(at));
            col += Cells(lines[line], at, n); at += n;
        }
        preferred ??= col;
        i += delta;
        while (i < 0 && line > 0) { parts = Wrap(--line, columns).ToList(); i += parts.Count; }
        while (i >= parts.Count && line + 1 < lines.Length) { i -= parts.Count; parts = Wrap(++line, columns).ToList(); }
        var part = parts[Math.Clamp(i, 0, parts.Count - 1)];
        int pos = Position(part, preferred.Value);
        // A continuation boundary belongs to the next row; keep vertical motion on this row.
        if (part.End < lines[line].Length && pos == StartOf(line) + part.End)
            pos = StartOf(line) + part.Start + StringInfo.ParseCombiningCharacters(lines[line][part.Start..part.End])[^1];
        return pos;
    }

    /// <summary>Draw the measured Markdown source with syntax-colored literal punctuation.
    /// The returned entries give the original source line for click-to-jump.</summary>
    public IReadOnlyList<SourcePiece> Paint(Canvas canvas, Rect area, Theme theme, int active, bool ascii = false) =>
        Paint(canvas, area, theme, active, ascii, null);

    internal IReadOnlyList<SourcePiece> Paint(Canvas canvas, Rect area, Theme theme, int active, bool ascii, DocumentCursor? buffer)
    {
        int gutter = Digits + 3;
        Measure(active, area.Width - gutter - (buffer == null ? 0 : 1), area.Height, buffer?.Cursor ?? -1);
        if (palette != theme) { colors.Clear(); palette = theme; }
        canvas.PushClip(area);
        try
        {
            canvas.Fill(area, theme.Surface);
            for (int y = 0; y < visible.Count; y++)
            {
                var part = visible[y];
                var row = pieces[y];
                int py = area.Y + y, x = area.X + gutter;
                bool current = row.Number == active;
                var background = current ? Rgb.Lerp(theme.Surface, theme.Primary, .09) : theme.Surface;
                if (current) canvas.Fill(area.Row(y), background);
                string number = row.Continuation ? (ascii ? ">" : "↳") : row.Number.ToString();
                canvas.Text(area.X, py, number.PadLeft(Digits + 1), current ? theme.Primary : Rgb.Lerp(theme.Muted, theme.Text, .34));
                string text = lines[part.Line];
                int first = StartOf(part.Line);
                if (!colors.TryGetValue(part.Line, out var paint))
                {
                    if (colors.Count >= 192) colors.Clear();
                    paint = syntax.Color(row.Number, text, theme);
                    if (text.Length < 16384) colors.Add(part.Line, paint);
                }
                for (int i = part.Start; i < part.End && x < area.Right;)
                {
                    int n = StringInfo.GetNextTextElementLength(text.AsSpan(i));
                    int offset = first + i;
                    bool caret = buffer?.Cursor == offset;
                    bool selected = buffer != null && offset >= buffer.SelectionStart && offset < buffer.SelectionStart + buffer.SelectionLength;
                    var ink = caret || selected ? theme.Background : paint[i].Ink;
                    var paper = caret ? theme.Primary : selected ? theme.Secondary : background;
                    if (text[i] is >= ' ' and <= '~' && n == 1) canvas.Set(x++, py, text[i], ink, paper, paint[i].Style);
                    else x += canvas.Text(x, py, text[i] == '\t' ? spaces : text.Substring(i, n), ink, paint[i].Style, area.Right - x, paper);
                    i += n;
                }
                if (part.End == text.Length && buffer?.Cursor == first + part.End)
                    canvas.Set(x, py, ' ', theme.Background, theme.Primary);
            }
        }
        finally { canvas.PopClip(); }
        return pieces;
    }
}

internal sealed class SourceLines(TextSnapshot source)
{
    private readonly Dictionary<int, string> cache = [];
    public TextSnapshot Source { get; private set; } = source;
    public int Length => Source.LineCount;
    public void Reset(TextSnapshot next) { Source = next; cache.Clear(); }
    public string this[int index]
    {
        get
        {
            if (cache.TryGetValue(index, out string? line)) return line;
            if (cache.Count >= 256) cache.Clear();
            return cache[index] = Source.GetLine(index);
        }
    }
}
