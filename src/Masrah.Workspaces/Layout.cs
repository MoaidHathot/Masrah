namespace Masrah.Workspaces;

public enum Align { Stretch, Start, Center, End }

public sealed record View(int Width, int Height, Action<Frame, Rect> Paint) : IWidget
{
    public void Draw(Frame frame, Rect area) => Paint(frame, area);
}

public sealed class Grid : IWidget
{
    private readonly record struct Entry(IWidget Child, int Col, int Row, int Across, int Down, Align X, Align Y);
    private readonly List<Entry> cells = [];
    private readonly Track[] columns, rows;
    private readonly Rect[] xs, ys;
    public int Width { get; init; } = 80;
    public int Height { get; init; } = 24;
    public int Gap { get; init; }
    public bool RightToLeft { get; init; }

    public Grid(Track[] columns, Track[] rows)
    {
        this.columns = columns.ToArray();
        this.rows = rows.ToArray();
        xs = new Rect[columns.Length];
        ys = new Rect[rows.Length];
    }
    public Grid Add(IWidget child, int column, int row, int columnSpan = 1, int rowSpan = 1,
        Align horizontal = Align.Stretch, Align vertical = Align.Stretch)
    {
        if (column < 0 || columnSpan < 1 || column > xs.Length - columnSpan) throw new ArgumentOutOfRangeException(nameof(column));
        if (row < 0 || rowSpan < 1 || row > ys.Length - rowSpan) throw new ArgumentOutOfRangeException(nameof(row));
        cells.Add(new(child, column, row, columnSpan, rowSpan, horizontal, vertical));
        return this;
    }
    public void Draw(Frame frame, Rect area)
    {
        area.Split(columns, xs, true, Gap);
        area.Split(rows, ys, false, Gap);
        foreach (var item in cells)
        {
            var x = xs[item.Col].X;
            var y = ys[item.Row].Y;
            var w = xs[item.Col + item.Across - 1].Right - x;
            var h = ys[item.Row + item.Down - 1].Bottom - y;
            if (RightToLeft) x = area.Right - (x - area.X) - w;
            Fit(ref x, ref w, item.Child.Width, item.X);
            Fit(ref y, ref h, item.Child.Height, item.Y);
            frame.Widget(item.Child, new(x, y, w, h));
        }
    }
    private static void Fit(ref int origin, ref int size, int preferred, Align align)
    {
        if (align == Align.Stretch || preferred >= size) return;
        origin += align == Align.End ? size - preferred : align == Align.Center ? (size - preferred) / 2 : 0;
        size = preferred;
    }
}

/// <summary>Horizontal flex lines in integer cells. Freeze min/max constrained items and redistribute the remainder.</summary>
public sealed class Flex : IWidget
{
    private readonly record struct Item(IWidget Widget, int Basis, int Grow, int Shrink, int Min, int Max);
    private readonly List<Item> items = [];
    private int[] widths = [];
    public int Gap { get; init; } = 1;
    public bool Wrap { get; init; } = true;
    public int Width { get; init; } = 80;
    public int Height { get; init; } = 8;
    public Flex Add(IWidget widget, int grow = 1, int shrink = 1, int min = 1, int max = int.MaxValue, int? basis = null)
    {
        if (min < 0 || max < min || grow < 0 || shrink < 0) throw new ArgumentOutOfRangeException(nameof(min));
        items.Add(new(widget, Math.Clamp(basis ?? widget.Width, min, max), grow, shrink, min, max));
        return this;
    }
    public void Draw(Frame f, Rect area)
    {
        if (widths.Length < items.Count) widths = new int[items.Count];
        var y = area.Y;
        var gap = Math.Max(0, Gap);
        for (var first = 0; first < items.Count && y < area.Bottom;)
        {
            var end = first;
            var line = 1;
            long used = 0;
            for (; end < items.Count; end++)
            {
                var item = items[end];
                var size = (long)item.Basis + (first == end ? 0 : gap);
                if (Wrap && end != first && used + size > area.Width) break;
                widths[end] = item.Basis;
                used += size;
                line = Math.Max(line, item.Widget.Height);
            }
            var space = area.Width - used;
            while (space != 0)
            {
                double total = 0;
                for (var i = first; i < end; i++) total += Weight(i, space > 0);
                if (total == 0) break;
                var prior = space;
                for (var i = first; i < end && space != 0; i++)
                {
                    var weight = Weight(i, space > 0);
                    if (weight == 0) continue;
                    var next = (int)Math.Clamp(widths[i] + (long)(space * weight / total), items[i].Min, items[i].Max);
                    space -= next - widths[i];
                    widths[i] = next;
                    total -= weight;
                }
                if (prior == space) break;
            }
            var x = area.X;
            for (var i = first; i < end && x < area.Right; i++)
            {
                var width = Math.Min(area.Right - x, widths[i]);
                f.Widget(items[i].Widget, new(x, y, width, Math.Min(area.Bottom - y, line)));
                x += width + gap;
            }
            first = end;
            y += line + gap;
        }
    }
    private double Weight(int i, bool grow)
    {
        var it = items[i];
        if (grow) return widths[i] < it.Max ? it.Grow : 0;
        return widths[i] > it.Min ? (double)it.Shrink * it.Basis : 0;
    }
}

public sealed record Responsive(int Breakpoint, IWidget Compact, IWidget Wide) : IWidget
{
    public int Width => Wide.Width;
    public int Height => Wide.Height;
    public void Draw(Frame frame, Rect area) => frame.Widget(area.Width >= Breakpoint ? Wide : Compact, area);
}

public sealed record Constrained(IWidget Content, int MaxWidth = int.MaxValue, int MaxHeight = int.MaxValue,
    double? Aspect = null, int MinWidth = 0, int MinHeight = 0) : IWidget
{
    public int Width => Math.Clamp(Content.Width, MinWidth, MaxWidth);
    public int Height => Math.Clamp(Content.Height, MinHeight, MaxHeight);
    public void Draw(Frame frame, Rect area)
    {
        var w = Math.Min(MaxWidth, area.Width);
        var h = Math.Min(MaxHeight, area.Height);
        if (Aspect is > 0)
        {
            var ratio = Aspect.Value * (frame.CellSize is { } size ? (double)size.Height / size.Width : 2);
            if (w > h * ratio) w = (int)Math.Round(h * ratio); else h = (int)Math.Round(w / ratio);
        }
        frame.Widget(Content, area.Center(w, h));
    }
}

public sealed class Overlay(params IWidget[] layers) : IWidget
{
    public int Width => layers.Length == 0 ? 0 : layers.Max(x => x.Width);
    public int Height => layers.Length == 0 ? 0 : layers.Max(x => x.Height);
    public void Draw(Frame frame, Rect area) { foreach (var layer in layers) frame.Widget(layer, area); }
}
