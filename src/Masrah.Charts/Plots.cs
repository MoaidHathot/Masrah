using System.Numerics;

namespace Masrah.Charts;

public readonly record struct Candle(double Open, double High, double Low, double Close);
public readonly record struct Interval(string Label, double Start, double End, int Lane, Rgb Color, int DependsOn = -1);
public sealed record Branch(string Label, double Weight, Rgb Color, params Branch[] Children);
public readonly record struct Node(string Label, Vector2 Position, Rgb Color);

/// <summary>Stateless plots. The optional target registers a hotspot for each visible datum, in input order.</summary>
public static class Plots
{
    public static int[] Histogram(ReadOnlySpan<double> samples, double low, double high, int buckets)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(buckets);
        if (!(high > low) || !double.IsFinite(high - low)) throw new ArgumentException("Invalid bucket range.");
        var counts = new int[buckets];
        foreach (var v in samples)
            if (v >= low && v <= high) counts[Math.Min(buckets - 1, (int)((v - low) / (high - low) * buckets))]++;
        return counts;
    }

    public static void Bars(Canvas canvas, Rect area, ReadOnlySpan<int> counts, Rgb color, string? target = null)
    {
        int peak = 1;
        foreach (var value in counts) peak = Math.Max(value, peak);
        for (int i = 0; i < counts.Length; i++)
        {
            int h = (int)Math.Ceiling(Math.Max(0, counts[i]) / (double)peak * area.Height);
            var bar = Slice(area, i, counts.Length).Row(area.Height - h, h);
            canvas.Fill(bar, color);
            if (target != null) canvas.Register(bar, target, i);
        }
    }

    private static Rect Slice(Rect area, int i, int count)
    {
        int left = (int)((long)i * area.Width / count), right = (int)((long)(i + 1) * area.Width / count);
        return new(area.X + left, area.Y, right - left, area.Height);
    }

    public static void Heatmap(Canvas canvas, Rect area, double[,] values, Rgb cold, Rgb hot, string? target = null)
    {
        int rows = values.GetLength(0), columns = values.GetLength(1);
        for (int y = 0; y < rows; y++)
        for (int x = 0; x < columns; x++)
        {
            if (!double.IsFinite(values[y,x])) continue;
            int start = y * area.Height / rows;
            var cell = Slice(area.Row(start, (y + 1) * area.Height / rows - start), x, columns);
            canvas.Fill(cell, Rgb.Lerp(cold, hot, Math.Clamp(values[y,x], 0, 1)));
            if (target != null) canvas.Register(cell, target, y * columns + x);
        }
    }

    public static void Candles(Canvas canvas, Rect area, IReadOnlyList<Candle> data, Rgb rise, Rgb fall, string? target = null)
    {
        area = area.Intersect(canvas.Clip);
        if (data.Count == 0 || area.IsEmpty) return;
        double low = double.MaxValue, high = double.MinValue;
        foreach (var c in data)
        {
            if (!double.IsFinite(c.Low) || !double.IsFinite(c.High) || !double.IsFinite(c.Open) || !double.IsFinite(c.Close)
                || c.Low > Math.Min(c.Open, c.Close) || c.High < Math.Max(c.Open, c.Close))
                throw new ArgumentException("Candles require finite prices with both open and close inside the range.", nameof(data));
            low = Math.Min(c.Low, low);
            high = Math.Max(c.High, high);
        }
        if (!double.IsFinite(high - low)) throw new ArgumentException("Price range is too large.", nameof(data));
        int Row(double v) => area.Y + (high == low ? area.Height / 2 : (int)Math.Round((high - v) / (high - low) * (area.Height - 1)));
        for (int i = 0; i < data.Count; i++)
        {
            var c = data[i];
            var slot = Slice(area, i, data.Count);
            if (slot.IsEmpty) continue;
            var color = c.Close >= c.Open ? rise : fall;
            int top = Row(c.High), bottom = Row(c.Low);
            for (int y = Math.Max(area.Y, top); y <= Math.Min(bottom, area.Bottom - 1); y++)
                canvas.Set(slot.X + slot.Width / 2, y, canvas.Ascii ? '|' : '│', color);
            int a = Row(c.Open), b = Row(c.Close);
            canvas.Fill(new Rect(slot.X, Math.Min(a,b), Math.Max(1, slot.Width - 1), Math.Abs(a - b) + 1).Intersect(slot), color);
            if (target != null) canvas.Register(slot, target, i);
        }
    }

    public static void Waterfall(Canvas canvas, Rect area, ReadOnlySpan<double> changes, Rgb rise, Rgb fall, string? target = null)
    {
        double total = 0;
        var steps = new Candle[changes.Length];
        for (int i = 0; i < changes.Length; i++)
        {
            var before = total;
            total += changes[i];
            steps[i] = new(before, Math.Max(before, total), Math.Min(before, total), total);
        }
        Candles(canvas, area, steps, rise, fall, target);
    }

    public static void Gauge(Canvas canvas, Rect area, double fraction, Rgb fill, Rgb track, bool radial = false)
    {
        if (area.IsEmpty) return;
        fraction = Math.Clamp(fraction, 0, 1);
        if (!radial)
        {
            canvas.Fill(area, track);
            canvas.Fill(area with { Width = (int)Math.Round(fraction * area.Width) }, fill);
            return;
        }
        var s = new PixelSurface(area.Width, area.Height);
        var pen = new Sketch(s);
        float radius = Math.Min(s.Width, s.Height) * .4f;
        const float start = .75f * MathF.PI, sweep = 1.5f * MathF.PI;
        pen.Arc(area.Width, area.Height * 2, radius, start, start + sweep, radius / 4, track.ToVector());
        if (fraction > 0) pen.Arc(area.Width, area.Height * 2, radius, start, start + sweep * (float)fraction, radius / 4, fill.ToVector());
        s.Present(canvas, area.X, area.Y, default);
    }

    public static void Gantt(Canvas canvas, Rect area, IReadOnlyList<Interval> tasks, double from, double to, string? target = null)
    {
        if (area.IsEmpty || !(to > from)) return;
        int X(double t) => area.X + (int)(Math.Clamp((t - from) / (to - from), 0, 1) * area.Width);
        for (int i = 0; i < tasks.Count; i++)
        {
            var task = tasks[i];
            if ((uint)task.Lane >= area.Height || task.End <= from || task.Start >= to || task.Start >= task.End) continue;
            int x = X(task.Start), y = area.Y + task.Lane;
            if ((uint)task.DependsOn < tasks.Count && x > area.X)
            {
                var predecessor = tasks[task.DependsOn];
                int previous = Math.Clamp(predecessor.Lane, 0, area.Height - 1) + area.Y;
                canvas.HorizontalLine(X(predecessor.End), previous, Math.Max(0, x - X(predecessor.End)), task.Color);
                for (int row = Math.Min(previous, y); row <= Math.Max(previous, y); row++) canvas.Set(x - 1, row, row == y ? '>' : '|', task.Color);
            }
            var bar = new Rect(x, y, Math.Max(1, X(task.End) - x), 1);
            canvas.Fill(bar, task.Color);
            canvas.Text(x, y, task.Label, default, maxWidth: bar.Width);
            if (target != null) canvas.Register(bar, target, i);
        }
    }

    public static void Tree(Canvas canvas, Rect area, Branch root, bool flame = false, string? target = null)
    {
        int index = 0;
        Paint(area, root, 0);
        void Paint(Rect box, Branch branch, int depth)
        {
            if (box.IsEmpty || depth >= 128) return;
            var header = flame ? box.Row(box.Height - 1) : box.Row(0);
            canvas.Fill(flame ? header : box, branch.Color);
            canvas.Text(header.X, header.Y, branch.Label, default, maxWidth: header.Width);
            if (target != null) canvas.Register(header, target, index++);
            var children = flame ? box.Row(0, box.Height - 1) : box.Below(1);
            double sum = branch.Children.Sum(c => Math.Max(0, c.Weight)), used = 0;
            if (sum <= 0 || children.IsEmpty) return;
            if (flame) sum = Math.Max(sum, branch.Weight);
            bool horizontal = flame || children.Width > children.Height * 2;
            int length = horizontal ? children.Width : children.Height;
            int left = 0;
            foreach (var child in branch.Children)
            {
                used += Math.Max(0, child.Weight);
                int right = (int)Math.Round(used / sum * length);
                Paint(horizontal ? children with { X = children.X + left, Width = right - left } : children.Row(left, right - left), child, depth + 1);
                left = right;
            }
        }
    }

    /// <summary>Network positions are normalized. For maps pass longitude and latitude in degrees.</summary>
    public static void Network(Canvas canvas, Rect area, IReadOnlyList<Node> nodes, IEnumerable<(int From, int To)> edges,
        Rgb edge, bool geographic = false, string? target = null)
    {
        if (area.IsEmpty) return;
        var s = new PixelSurface(area.Width, area.Height);
        var pen = new Sketch(s);
        var points = new Vector2[nodes.Count];
        for (int i = 0; i < nodes.Count; i++)
        {
            Vector2 p = nodes[i].Position;
            if (geographic) p = new((p.X + 180) / 360, (90 - p.Y) / 180);
            points[i] = Vector2.Clamp(p, Vector2.Zero, Vector2.One) * new Vector2(s.Width - 1, s.Height - 1);
        }
        foreach (var (a,b) in edges) pen.Line(points[a], points[b], edge);
        for (int i = 0; i < nodes.Count; i++) pen.Circle(points[i].X, points[i].Y, 2, nodes[i].Color.ToVector());
        s.Present(canvas, area.X, area.Y, default);
        for (int i = 0; i < nodes.Count; i++)
        {
            int x = area.X + (int)points[i].X / 2, y = area.Y + (int)points[i].Y / 4;
            int size = canvas.Text(x + 1, y, nodes[i].Label, nodes[i].Color, maxWidth: area.Right - x - 1);
            if (target != null) canvas.Register(new(x, y, size + 1, 1), target, i);
        }
    }
}
