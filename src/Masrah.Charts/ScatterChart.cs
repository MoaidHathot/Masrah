using System.Numerics;

namespace Masrah.Charts;

/// <summary>XY points in data units (positive Y up). Zoom with the wheel, drag to pan or click to select the nearest visible point.</summary>
public sealed class ScatterChart(IReadOnlyList<Vector2> points, Vector2 minimum, Vector2 maximum)
{
    public PlotView View { get; } = new();
    public int Selected { get; private set; } = -1;
    private PixelSurface? pixels;
    private readonly Vector2 range = maximum.X > minimum.X && maximum.Y > minimum.Y &&
        float.IsFinite(maximum.X - minimum.X) && float.IsFinite(maximum.Y - minimum.Y)
        ? maximum - minimum : throw new ArgumentException("Expected finite, increasing bounds.");

    private bool Position(int index, out Vector2 uv)
    {
        var p = (points[index] - minimum) / range;
        uv = View.Project(new(p.X, 1 - p.Y));
        return uv.X is >= 0 and <= 1 && uv.Y is >= 0 and <= 1;
    }

    public bool Handle(InputEvent input, Rect area)
    {
        if (!View.Handle(input, area)) return false;
        if (input is KeyInput { Key: ConsoleKey.Home }) Selected = -1;
        if (input is MouseInput { Kind: MouseKind.Press } m)
        {
            var tap = new Vector2(m.X - area.X + .5f, (m.Y - area.Y + .5f) * 2);
            var size = new Vector2(area.Width, 2 * area.Height);
            float nearest = float.PositiveInfinity;
            Selected = -1;
            for (int i = 0; i < points.Count; i++)
            {
                if (!Position(i, out var p)) continue;
                float d = Vector2.DistanceSquared(p * size, tap);
                if (d < nearest) { nearest = d; Selected = i; }
            }
        }
        return true;
    }

    public void Draw(Canvas canvas, Rect area, Theme theme)
    {
        area = area.Intersect(canvas.Clip);
        if (area.IsEmpty) return;
        if (pixels?.Columns != area.Width || pixels.Rows != area.Height) pixels = new(area.Width, area.Height);
        pixels.Clear(theme.Background.ToVector());
        var size = new Vector2(pixels.Width - 1, pixels.Height - 1);
        var ink = theme.Primary.ToVector();
        for (int i = 0; i < points.Count; i++)
        {
            if (!Position(i, out var uv)) continue;
            var xy = uv * size;
            pixels.Add((int)xy.X, (int)xy.Y, ink);
        }
        if (Selected >= points.Count) Selected = -1;
        if (Selected >= 0 && Position(Selected, out var pos))
        {
            var xy = pos * size;
            new Sketch(pixels).Ring(xy.X, xy.Y, 4, 1.5f, theme.Accent.ToVector());
        }
        pixels.Present(canvas, area.X, area.Y, theme.Background);
    }
}
