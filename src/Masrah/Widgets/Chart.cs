namespace Masrah;

/// <summary>Fixed-size plots over live samples. Non-finite samples leave gaps.</summary>
public sealed class Chart : IWidget
{
    private readonly IReadOnlyList<double> values;
    private readonly bool bars;
    public int Width { get; }
    public int Height { get; }
    public Rgb? Color { get; set; }

    private Chart(IReadOnlyList<double> values, int width, int height, bool bars)
    {
        this.values = values;
        this.bars = bars;
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
    }

    public static Chart Sparkline(IReadOnlyList<double> samples, int width = 32) => new(samples, width, 1, false);
    public static Chart Bars(IReadOnlyList<double> samples, int width = 32, int height = 6) => new(samples, width, height, true);

    public void Draw(Frame f, Rect area)
    {
        if (values.Count == 0 || area.IsEmpty) return;
        var min = bars ? 0 : double.PositiveInfinity;
        var max = bars ? 0 : double.NegativeInfinity;
        for (var i = 0; i < values.Count; i++)
        {
            var v = values[i];
            if (!double.IsFinite(v)) continue;
            min = Math.Min(min, v);
            max = Math.Max(max, v);
        }
        if (max < min) return;
        var ink = Color ?? f.Theme.Primary;
        var scale = Math.Max(Math.Abs(min), Math.Abs(max));
        double Fraction(double v) => max == min ? 0.5 : (v / scale - min / scale) / (max / scale - min / scale);
        var zero = bars ? (int)Math.Round(area.Height * Fraction(0)) : 0;
        var chars = f.Canvas.Ascii ? ".:-=+*#@" : "▁▂▃▄▅▆▇█";
        for (var x = 0; x < area.Width; x++)
        {
            var i = values.Count <= area.Width ? (int)((long)x * values.Count / area.Width)
                : area.Width == 1 ? values.Count - 1 : (int)((long)x * (values.Count - 1) / (area.Width - 1));
            var v = values[i];
            if (!double.IsFinite(v)) continue;
            if (!bars)
            {
                f.Canvas.Set(area.X + x, area.Y, chars[Math.Clamp((int)(7 * Fraction(v)), 0, 7)], ink);
                continue;
            }
            var y = (int)Math.Round(area.Height * Fraction(v));
            for (var row = Math.Min(zero, y); row < Math.Max(zero, y); row++)
                f.Canvas.Set(area.X + x, area.Bottom - row - 1, f.Canvas.Ascii ? '#' : '█', v < 0 ? f.Theme.Danger : ink);
        }
    }
}
