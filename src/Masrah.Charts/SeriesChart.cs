using System.Numerics;

namespace Masrah.Charts;

public enum SeriesStyle { Line, Area, Stacked, Scatter }

/// <summary>Shared sample axis. Update the series lists in place on the owner thread.</summary>
public sealed class SeriesChart
{
    private sealed record Trace(string Name, IReadOnlyList<double> Data, Rgb Color);
    private readonly List<Trace> traces = [];
    private PixelSurface? surface;
    private double[] sums = [];
    private int window, skip, cursor = -1;
    public int Selected => cursor;
    public SeriesStyle Style { get; set; }
    public bool Legend { get; set; } = true;
    public Func<int, string>? AxisLabel { get; set; }

    public SeriesChart Series(string name, IReadOnlyList<double> data, Rgb color)
    {
        ArgumentNullException.ThrowIfNull(data);
        traces.Add(new(name, data, color));
        return this;
    }

    private int Count
    {
        get
        {
            int count = 0;
            foreach (var trace in traces) count = Math.Max(count, trace.Data.Count);
            return count;
        }
    }

    public bool Handle(InputEvent input, Rect area)
    {
        int n = Count;
        if (n == 0) { cursor = -1; skip = 0; return false; }
        if (area.IsEmpty) return false;
        int size = window == 0 ? n : Math.Min(n, window);
        skip = Math.Clamp(skip, 0, n - size);
        if (cursor >= n) cursor = -1;
        int first = Math.Max(0, n - size - skip);
        if (input is MouseInput m && area.Contains(m.X, m.Y))
        {
            if (m is { Kind: MouseKind.Press, Button: 0 })
            {
                cursor = first + (int)Math.Round((m.X - area.X) * (double)(size - 1) / Math.Max(1, area.Width - 1));
                return true;
            }
            if (m.Kind is MouseKind.WheelUp or MouseKind.WheelDown)
                input = new KeyInput(m.Kind == MouseKind.WheelUp ? ConsoleKey.UpArrow : ConsoleKey.DownArrow);
        }
        if (input is not KeyInput { Kind: not KeyEventKind.Release } key) return false;
        switch (key.Key)
        {
            case ConsoleKey.Home: skip = window = 0; cursor = -1; return true;
            case ConsoleKey.UpArrow: window = Math.Min(n, Math.Max(2, size / 2)); break;
            case ConsoleKey.DownArrow: window = size >= n / 2 ? 0 : size * 2; break;
            case ConsoleKey.LeftArrow or ConsoleKey.RightArrow:
                cursor = Math.Clamp((cursor < 0 ? n - skip - 1 : cursor) + (key.Key == ConsoleKey.LeftArrow ? -1 : 1), 0, n - 1);
                skip = Math.Clamp(skip, Math.Max(0, n - size - cursor), Math.Min(n - size, n - 1 - cursor));
                return true;
            case ConsoleKey.PageUp or ConsoleKey.PageDown:
                int delta = Math.Max(1, size - 1) * (key.Key == ConsoleKey.PageUp ? 1 : -1);
                skip = (int)Math.Clamp((long)skip + delta, 0, n - size);
                cursor = Math.Clamp(cursor, n - skip - size, n - skip - 1);
                return true;
            default: return false;
        }
        size = window == 0 ? n : window;
        skip = cursor < 0 ? 0 : Math.Clamp(n - cursor - size / 2, 0, n - size);
        return true;
    }

    public void Draw(Canvas c, Rect bounds, Rgb background)
    {
        var area = c.Clip.Intersect(bounds);
        if (area.IsEmpty) return;
        c.Fill(area, background);
        int n = Count;
        if (n == 0) { cursor = -1; skip = 0; return; }
        int size = window == 0 ? n : Math.Min(window, n);
        skip = Math.Clamp(skip, 0, n - size);
        int first = n - size - skip, end = first + size;
        if (cursor >= n) cursor = -1;
        if (cursor >= 0 && (cursor < first || cursor >= end))
        {
            first = Math.Clamp(cursor - size / 2, 0, n - size);
            end = first + size;
            skip = n - end;
        }
        if (Legend)
        {
            int x = area.X, sample = cursor >= first && cursor < end ? cursor : end - 1;
            if (AxisLabel != null) x += c.Text(x, area.Y, AxisLabel(sample) + "  ", traces[0].Color, maxWidth: area.Width);
            foreach (var t in traces)
                if (sample < t.Data.Count && x < area.Right)
                    x += c.Text(x, area.Y, $"{t.Name} {t.Data[sample]:0.##}  ", t.Color, CellStyle.Bold, area.Right - x);
            area = area.Below(1);
            if (area.IsEmpty) return;
        }
        if (surface?.Columns != area.Width || surface.Rows != area.Height) surface = new(area.Width, area.Height);
        var plot = surface;
        plot.Clear(background.ToVector());
        double min = 0, max = 0;
        bool stacked = Style == SeriesStyle.Stacked;
        for (int i = first; i < end; i++)
        {
            double total = 0;
            foreach (var t in traces)
            {
                if (i >= t.Data.Count || !double.IsFinite(t.Data[i])) continue;
                total = stacked ? total + t.Data[i] : t.Data[i];
                min = Math.Min(min, total);
                max = Math.Max(max, total);
            }
        }
        if (min == max) max = min + 1;
        float X(int i) => (float)((i - first) * (double)(plot.Width - 1) / Math.Max(1, size - 1));
        double divisor = double.IsFinite(max - min) ? 1 : .5;
        float Y(double value) => (float)((max * divisor - value * divisor) / (max * divisor - min * divisor) * (plot.Height - 1));
        var pen = new Sketch(plot);
        if (cursor >= first && cursor < end) pen.Line(new(X(cursor), 0), new(X(cursor), plot.Height - 1), traces[0].Color, 1, .45f);
        if (stacked)
        {
            if (sums.Length < size) sums = new double[size];
            else Array.Clear(sums, 0, size);
        }
        foreach (var trace in traces)
        {
            Vector2? previous = null;
            float baseY = 0;
            for (int i = first; i < end && i < trace.Data.Count; i++)
            {
                double v = trace.Data[i];
                if (!double.IsFinite(v)) { previous = null; continue; }
                var bottom = stacked ? sums[i - first] : 0;
                if (stacked) sums[i - first] += v;
                var point = new Vector2(X(i), Y(bottom + v));
                if (previous is { } p && Style != SeriesStyle.Scatter)
                {
                    if (Style is SeriesStyle.Area or SeriesStyle.Stacked)
                        pen.Polygon([p, point, new(point.X, Y(bottom)), new(p.X, baseY)], trace.Color, stacked ? .8f : .35f);
                    pen.Line(p, point, trace.Color, 1.4f);
                }
                else plot.SetPixel((int)point.X, (int)point.Y, trace.Color);
                previous = point;
                baseY = Y(bottom);
            }
        }
        plot.Present(c, area.X, area.Y, background);
    }
}
