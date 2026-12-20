using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Masrah.Globalization;

public readonly record struct VisualCluster(string Text, int LogicalIndex, int Column, int Width, bool Reversed);
public readonly record struct TextRun(string Text, Rgb Color, CellStyle Style = CellStyle.None, string? Link = null);

/// <summary>A clipped field projection. All columns, including mouse coordinates, are relative to the field.</summary>
public readonly struct VisualWindow
{
    public VisualLine Line { get; }
    public int Columns { get; }
    public int Origin { get; }
    public int CaretColumn { get; }
    public int CaretWidth { get; }

    internal VisualWindow(VisualLine line, int columns, int index, bool alignRight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
        Line = line;
        Columns = columns;
        int caret = line.ColumnAt(index);
        CaretWidth = Math.Min(line.ClusterAt(caret)?.Width ?? 1, columns);
        Origin = Math.Clamp(alignRight ? columns - line.Width : 0, -caret, columns - CaretWidth - caret);
        CaretColumn = caret + Origin;
    }

    public void Draw(Canvas canvas, int x, int y, Rgb color) => Line.Draw(canvas, new Rect(x, y, Columns, 1), color, Origin);

    /// <summary>Return a logical insertion offset, or -1 on the clipped half of a wide grapheme.</summary>
    public int HitTest(int column)
    {
        int hit = Math.Clamp(column, 0, Columns - 1) - Origin;
        // Alignment is independent of order. A right-aligned logical fallback
        // still advances toward the right, even when the text is Hebrew.
        if (hit < 0) return Line.ReorderedRtl ? Line.Length : 0;
        if (hit >= Line.Width) return Line.ReorderedRtl ? 0 : Line.Length;
        if (Line.ClusterAt(hit) is not { } item || item.Column + Origin < 0 || item.Column + Origin + item.Width > Columns)
            return -1;
        return item.LogicalIndex;
    }
}

/// <summary>One sanitized line. Indices are UTF-16 offsets; columns are terminal cells.</summary>
public sealed class VisualLine
{
    internal VisualLine(VisualCluster[] clusters, int width, int length, bool reorderedRtl)
    {
        Clusters = Array.AsReadOnly(clusters);
        Width = width;
        Length = length;
        ReorderedRtl = reorderedRtl;
    }

    public IReadOnlyList<VisualCluster> Clusters { get; }
    public int Width { get; }
    public int Length { get; }
    internal bool ReorderedRtl { get; }

    public VisualWindow Window(int columns, int logicalIndex, bool alignRight) => new(this, columns, logicalIndex, alignRight);

    internal VisualCluster? ClusterAt(int column)
    {
        if ((uint)column >= (uint)Width) return null;
        int lo = 0, hi = Clusters.Count;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            var item = Clusters[mid];
            if (column < item.Column) hi = mid;
            else if (column >= item.Column + item.Width) lo = mid + 1;
            else return item;
        }
        return null;
    }

    /// <summary>Origin of this line relative to a field, keeping the requested caret in view.
    /// Subtract this origin from the pointer column before calling HitTest.</summary>
    public int FieldOrigin(int columns, int logicalIndex, bool alignRight)
    {
        return Window(columns, logicalIndex, alignRight).Origin;
    }

    /// <summary>Paint a visual line directly. Do not reorder clusters a second time through a canvas transform.</summary>
    public void Draw(Canvas canvas, Rect row, Rgb color, int origin = 0) => Paint(canvas, row, origin, color, null, null);

    internal void Paint(Canvas canvas, Rect row, int origin, Rgb color, IReadOnlyList<TextRun>? runs, int[]? ends)
    {
        if (row.IsEmpty) return;
        var transform = canvas.TextTransform;
        try
        {
            canvas.TextTransform = null;
            foreach (var cluster in Clusters)
            {
                long col = (long)origin + cluster.Column;
                if (col + cluster.Width > row.Width) break;
                if (col < 0 || cluster.Width == 0) continue;
                TextRun run = new("", color);
                if (runs != null && ends != null)
                {
                    // First run ending after this grapheme's logical start. Empty runs
                    // and style boundaries inside a cluster cannot split a grapheme.
                    int lo = 0, hi = ends.Length;
                    while (lo < hi)
                    {
                        int mid = lo + (hi - lo) / 2;
                        if (ends[mid] <= cluster.LogicalIndex) lo = mid + 1;
                        else hi = mid;
                    }
                    run = runs[lo];
                }
                canvas.Text(row.X + (int)col, row.Y, cluster.Text, run.Color, run.Style, row.Width - (int)col, link: run.Link);
            }
        }
        finally { canvas.TextTransform = transform; }
    }
    public int HitTest(int column) => ClusterAt(column)?.LogicalIndex ?? -1;

    public int ColumnAt(int index)
    {
        VisualCluster last = default;
        foreach (var cluster in Clusters)
        {
            if (index >= cluster.LogicalIndex && index < cluster.LogicalIndex + cluster.Text.Length) return cluster.Column;
            if (cluster.LogicalIndex >= last.LogicalIndex) last = cluster;
        }
        if (index != Length) throw new ArgumentOutOfRangeException(nameof(index));
        if (!last.Reversed) return last.Column + last.Width;
        // A reversed run may end next to a wide glyph from the preceding run.
        // A terminal block cursor cannot start on its continuation cell.
        return ClusterAt(last.Column - 1)?.Column ?? -1;
    }
}

public static partial class Bidi
{
    public static VisualLine DrawRuns(Canvas canvas, Rect row, IReadOnlyList<TextRun> runs, Direction direction = Direction.Auto)
    {
        var logical = new StringBuilder();
        var ends = new int[runs.Count];
        for (int i = 0; i < runs.Count; i++)
        {
            logical.Append(DisplayText.Sanitize(runs[i].Text));
            ends[i] = logical.Length;
        }
        string text = logical.ToString();
        var layout = Layout(text, direction, canvas.StrictAscii);
        bool rtl = direction == Direction.RightToLeft || direction == Direction.Auto && RightToLeft(text);
        layout.Paint(canvas, row, rtl ? row.Width - layout.Width : 0, default, runs, ends);
        return layout;
    }

    public static bool RightToLeft(string text)
    {
        foreach (var ch in text)
            if (char.IsLetter(ch)) return IsRtl(ch);
        return false;
    }

    private static bool IsRtl(char ch) => ch is >= '\u0590' and <= '\u08ff' or >= '\ufb1d' and <= '\ufdff' or >= '\ufe70' and <= '\ufefc';

    public static bool NeedsLayout(string text) => text.AsSpan().ContainsAnyInRange('\u0590', '\u08ff') ||
        text.AsSpan().ContainsAnyInRange('\ufb1d', '\ufdff') || text.AsSpan().ContainsAnyInRange('\ufe70', '\ufefc');

    public static string ForTerminal(string text) => NeedsLayout(text)
        ? string.Concat(Layout(text).Clusters.Select(c => c.Text)) : text;

    public static VisualLine Layout(string text, Direction direction = Direction.Auto, bool ascii = false)
    {
        var clean = DisplayText.Sanitize(text);
        var starts = StringInfo.ParseCombiningCharacters(clean);
        var items = new VisualCluster[starts.Length];
        var positions = new int[items.Length];
        var mapped = clean.Length > 0 && direction != Direction.Logical && Icu.Value is { } api && Map(api, clean, direction, starts, positions, items);
        if (mapped) Array.Sort(positions, items);
        int column = 0;
        for (int i = 0; i < items.Length; i++)
        {
            if (!mapped) items[i] = new(StringInfo.GetNextTextElement(clean, starts[i]), starts[i], 0, 0, false);
            int width = DisplayText.GraphemeWidth(items[i].Text);
            if (ascii && width > 1) width = 1;
            items[i] = items[i] with { Column = column, Width = width };
            column += width;
        }
        bool rtl = mapped && (direction == Direction.RightToLeft || direction == Direction.Auto && RightToLeft(clean));
        return new(items, column, clean.Length, rtl);
    }

    private static bool Map(Api api, string clean, Direction direction, int[] starts, int[] positions, VisualCluster[] items)
    {
        var input = Marshal.StringToHGlobalUni(clean);
        nint shaped = 0, handle = 0;
        try
        {
            handle = api.Open();
            if (handle == 0) return false;
            int error = 0;
            byte level = direction switch { Direction.LeftToRight => 0, Direction.RightToLeft => 1, _ => 0xfe };
            api.Set(handle, input, clean.Length, level, 0, ref error);
            if (error > 0) return false;
            shaped = Marshal.AllocHGlobal(checked(clean.Length * 2));
            // Fixed spaces near ligatures keep lam-alef offsets stable across style boundaries.
            if (api.Shape(input, clean.Length, shaped, clean.Length, 9, ref error) != clean.Length || error > 0) return false;
            var glyphs = Marshal.PtrToStringUni(shaped, clean.Length)!;
            for (int i = 0; i < starts.Length; i++)
            {
                int start = starts[i];
                positions[i] = api.Index(handle, start, ref error);
                if (error > 0) return false;
                bool reversed = (api.Level(handle, start) & 1) != 0;
                string cluster = glyphs[start..(i + 1 == starts.Length ? glyphs.Length : starts[i + 1])];
                if (reversed && !char.IsSurrogate(cluster[0]) && api.Mirror(cluster[0]) is int mirrored && mirrored != cluster[0])
                    cluster = char.ConvertFromUtf32(mirrored) + cluster[1..];
                items[i] = new(cluster, start, 0, 0, reversed);
            }
            return true;
        }
        finally
        {
            if (handle != 0) api.Close(handle);
            Marshal.FreeHGlobal(shaped);
            Marshal.FreeHGlobal(input);
        }
    }
}
