using System.Globalization;
using System.Text;

namespace Masrah.Globalization;

public enum TextWrapping { Word, Character, Code, None }
public sealed record InlineObject(int Width, int Height, Action<Canvas, Rect> Draw, string Description);
public readonly record struct LayoutSpan(string Text, Rgb Ink, CellStyle Style = CellStyle.None, Rgb? Paper = null,
    string? Link = null, InlineObject? Object = null);
public readonly record struct TextHit(int Offset, int Length, string? Link, InlineObject? Object);
public readonly record struct TextMark(int Start, int Length, Rgb Paper, Rgb? Ink = null);

/// <summary>One layout for rendering, selection and hit testing. Offsets are in the logical
/// source; soft wraps never add characters. One U+FFFC stands for each inline object.</summary>
public sealed class TextLayout
{
    private readonly record struct Glyph(int Offset, int Length, int Span, string Text, int Width, int Height);
    private readonly record struct Placement(Glyph Glyph, Rect Bounds);
    private readonly List<Placement> placements = [];
    private readonly List<(int Top, int Start, int End, int Offset)> rows = [];
    private readonly LayoutSpan[] spans;
    public string Text { get; }
    public int Columns { get; }
    public int Height { get; private set; }
    public int LineCount => rows.Count;
    public TextLayout(IEnumerable<LayoutSpan> runs, int columns, TextWrapping wrapping = TextWrapping.Word,
        Direction direction = Direction.Auto, int tabSize = 4, Func<string, int>? width = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tabSize);
        Columns = columns; spans = runs.ToArray(); width ??= DisplayText.GraphemeWidth;
        var source = new StringBuilder();
        var ends = new int[spans.Length];
        for (int i = 0; i < spans.Length; i++)
        {
            if (spans[i].Object is { } obj)
            {
                if (obj.Width <= 0 || obj.Height <= 0) throw new ArgumentOutOfRangeException(nameof(runs));
                source.Append('\ufffc');
            }
            else source.Append(spans[i].Text);
            ends[i] = source.Length;
        }
        Text = source.ToString();
        var line = new List<Glyph>();
        int used = 0, boundary = 0, span = 0, lineStart = 0;
        void Emit(int count)
        {
            int start = placements.Count, left = 0, height = 1;
            void Place(Glyph g)
            {
                placements.Add(new(g, new(left, Height, g.Width, g.Height)));
                left += g.Width; height = Math.Max(height, g.Height);
            }
            bool bidi = direction == Direction.RightToLeft;
            for (int i = 0; i < count && !bidi && direction != Direction.Logical; i++) bidi = Bidi.NeedsLayout(line[i].Text);
            if (bidi)
            {
                var lookup = new Dictionary<int, int>();
                var logical = new StringBuilder();
                for (int i = 0; i < count; i++) { lookup[logical.Length] = i; logical.Append(line[i].Text); }
                foreach (var cluster in Bidi.Layout(logical.ToString(), direction).Clusters)
                {
                    var glyph = line[lookup[cluster.LogicalIndex]];
                    Place(glyph with { Text = cluster.Text });
                }
            }
            else for (int i = 0; i < count; i++) Place(line[i]);
            rows.Add((Height, start, placements.Count, lineStart));
            if (count > 0) lineStart = line[count - 1].Offset + line[count - 1].Length;
            Height = checked(Height + height);
            line.RemoveRange(0, count); used = boundary = 0;
            foreach (var glyph in line) used += glyph.Width;
        }
        for (int i = 0; i < Text.Length;)
        {
            while (ends[span] <= i) span++;
            int size = StringInfo.GetNextTextElementLength(Text.AsSpan(i));
            if (Text[i] is '\n' or '\r') { Emit(line.Count); i += size; lineStart = i; continue; }
            bool tab = Text[i] == '\t';
            string value = tab ? " " : DisplayText.Sanitize(Text.Substring(i, size));
            if (value.Length == 0) { i += size; continue; }
            var obj = spans[span].Object;
            int cells = tab ? tabSize - used % tabSize : obj?.Width ?? width(value);
            if (wrapping != TextWrapping.None && used > 0 && cells > columns - used)
            {
                Emit(boundary > 0 ? boundary : line.Count);
                if (tab) cells = tabSize - used % tabSize;
                if (used > 0 && cells > columns - used) { Emit(line.Count); if (tab) cells = tabSize; }
            }
            if (cells > columns && wrapping != TextWrapping.None) { cells = obj == null ? 1 : columns; value = "?"; }
            line.Add(new(i, size, span, value, Math.Max(0, cells), obj?.Height ?? 1));
            used += Math.Max(0, cells);
            if (wrapping is TextWrapping.Word or TextWrapping.Code && (char.IsWhiteSpace(Text[i]) || Text[i] == '-' ||
                wrapping == TextWrapping.Code && Text[i] is '.' or '/' or ',' or ';' or '(' or '[')) boundary = line.Count;
            i += size;
        }
        Emit(line.Count);
    }
    private int RowAt(int y)
    {
        int lo = 0, hi = rows.Count;
        while (lo + 1 < hi) { int mid = (lo + hi) / 2; if (rows[mid].Top <= y) lo = mid; else hi = mid; }
        return lo;
    }
    public TextHit? HitTest(int column, int row)
    {
        if ((uint)row >= Height || column < 0) return null;
        var line = rows[RowAt(row)];
        int lo = line.Start, hi = line.End;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            var item = placements[mid];
            if (column < item.Bounds.X) { hi = mid; continue; }
            if (column >= item.Bounds.Right) { lo = mid + 1; continue; }
            if (!item.Bounds.Contains(column, row)) return null;
            var style = spans[item.Glyph.Span];
            return new(item.Glyph.Offset, item.Glyph.Length, style.Link, style.Object);
        }
        return null;
    }
    /// <summary>Map a source caret, including an empty line or the final insertion point.</summary>
    public Rect CaretBounds(int offset)
    {
        if ((uint)offset > Text.Length) throw new ArgumentOutOfRangeException(nameof(offset));
        int lo = 0, hi = rows.Count;
        while (lo + 1 < hi) { int mid = (lo + hi) / 2; if (rows[mid].Offset <= offset) lo = mid; else hi = mid; }
        var row = rows[lo];
        for (int i = row.Start; i < row.End; i++)
        {
            var (glyph, bounds) = placements[i];
            if (offset >= glyph.Offset && offset < glyph.Offset + glyph.Length) return bounds;
        }
        return new(row.End == row.Start ? 0 : placements[row.End - 1].Bounds.Right, row.Top, 1, 1);
    }
    public int InsertionAt(int column, int row)
    {
        row = Math.Clamp(row, 0, Height - 1);
        if (HitTest(column, row) is { } hit) return hit.Offset;
        int index = RowAt(row);
        var line = rows[index];
        if (line.Start == line.End || column <= 0) return line.Offset;
        var end = placements[line.End - 1].Glyph;
        int last = end.Offset + end.Length;
        return index + 1 < rows.Count && last == rows[index + 1].Offset ? end.Offset : last;
    }
    public IEnumerable<Rect> Bounds(int start, int length)
    {
        if (length <= 0) yield break;
        foreach (var item in placements)
            if (item.Glyph.Offset < start + length && item.Glyph.Offset + item.Glyph.Length > start) yield return item.Bounds;
    }
    public IEnumerable<int> Find(string query, StringComparison comparison = StringComparison.OrdinalIgnoreCase)
    {
        if (string.IsNullOrEmpty(query)) yield break;
        for (int i = 0; (i = Text.IndexOf(query, i, comparison)) >= 0; i += query.Length) yield return i;
    }
    public void Draw(Canvas canvas, Rect area, int offset = 0, ReadOnlySpan<TextMark> marks = default)
    {
        if (area.IsEmpty || offset >= Height) return;
        var transform = canvas.TextTransform; canvas.TextTransform = null; canvas.PushClip(area);
        try
        {
            for (int r = RowAt(offset); r < rows.Count && rows[r].Top < offset + area.Height; r++)
            for (int i = rows[r].Start; i < rows[r].End; i++)
            {
                var (g, rect) = placements[i];
                var style = spans[g.Span];
                rect = rect with { X = area.X + rect.X, Y = area.Y + rect.Y - offset };
                if (rect.Intersect(canvas.Clip).IsEmpty) continue;
                if (style.Object is { } obj)
                {
                    canvas.PushClip(rect);
                    try { obj.Draw(canvas, rect); } finally { canvas.PopClip(); }
                    continue;
                }
                var ink = style.Ink; var paper = style.Paper;
                foreach (var mark in marks)
                    if (g.Offset < mark.Start + mark.Length && g.Offset + g.Length > mark.Start) { ink = mark.Ink ?? ink; paper = mark.Paper; }
                canvas.Text(rect.X, rect.Y, Text[g.Offset] == '\t' ? new string(' ', g.Width) : g.Text, ink, style.Style, rect.Width, paper, style.Link);
            }
        }
        finally { canvas.PopClip(); canvas.TextTransform = transform; }
    }
}
