using System.Numerics;

namespace Masrah.Examples;

// Both illustrated tours use a 320 x 180 sheet. An actor can have its own
// origin, rotation and scale, independent of the terminal's cell dimensions.
internal readonly partial struct Plate
{
    // An alternate drawing target can take the original transformed geometry. The
    // compiler removes these calls completely in the regular terminal builds.
    partial void CapturePolygon(ReadOnlySpan<Vector2> points, int color, ref bool sent);
    partial void CaptureRect(Vector2 a, Vector2 b, int color, ref bool sent);
    partial void CaptureLight(Vector2 center, float radius, int color, float strength, ref bool sent);
    partial void CaptureRipple(Vector2 start, float end, Vector3 color, float opacity, ref bool sent);
    private readonly Sketch pen;
    private readonly Vector2 origin, scale;
    private readonly float sin, cos, bend;
    private readonly bool mirror;
    private readonly int bottom;
    private PixelSurface Surface => pen.Surface;

    // Fine strokes need room to separate. Decide from the sheet resolution,
    // not the actor's changing apparent size, so details never pop in mid-flight.
    public bool Fine => scale.X >= 2 && scale.Y >= 2;

    public Plate(Sketch pen, float x = 0, float y = 0, float size = 1, float angle = 0, float bend = 0,
        int clipBottom = int.MaxValue, bool mirror = false)
    {
        this.pen = pen;
        scale = new(pen.Width / 320f, pen.Height / 180f);
        origin = new(x, y);
        sin = size * MathF.Sin(angle);
        cos = size * MathF.Cos(angle);
        this.bend = bend;
        this.mirror = mirror;
        bottom = Math.Min(clipBottom, pen.Height);
    }

    private Vector2 Map(float x, float y)
    {
        // Body waves propagate into the tail without bending the head.
        if (bend != 0 && x > 12) y += bend * (x - 12) * (x - 12) / 3600;
        if (mirror) x = -x;
        return (origin + new Vector2(x * cos - y * sin, y * cos + x * sin)) * scale;
    }

    public void Fill(int color, params ReadOnlySpan<Vector2> shape)
    {
        Span<Vector2> points = stackalloc Vector2[shape.Length];
        for (var i = 0; i < points.Length; i++) points[i] = Map(shape[i].X, shape[i].Y);
        Polygon(points, color);
    }

    private void Polygon(ReadOnlySpan<Vector2> points, int color)
    {
        var sent = false;
        CapturePolygon(points, color, ref sent);
        if (sent) return;
        if (bottom == pen.Height)
        {
            pen.Polygon(points, Rgb.Hex(color));
            return;
        }
        // Clip the breaching animal itself. Repainting the foreground from the
        // cached landscape would also erase the light moving across the water.
        Span<Vector2> clipped = stackalloc Vector2[points.Length * 2];
        var count = 0;
        var prev = points[^1];
        foreach (var point in points)
        {
            if ((prev.Y < bottom) != (point.Y < bottom))
                clipped[count++] = Vector2.Lerp(prev, point, (bottom - prev.Y) / (point.Y - prev.Y));
            if (point.Y < bottom) clipped[count++] = point;
            prev = point;
        }
        if (count >= 3) pen.Polygon(clipped[..count], Rgb.Hex(color));
    }

    public void Line(int color, float x, float y, float u, float v, float weight = 1.5f)
    {
        // Flat-ended strokes use the same allocation-free polygon path as the foliage.
        var start = Map(x, y);
        var end = Map(u, v);
        if (start == end) return;
        var direction = Vector2.Normalize(end - start);
        var radius = Math.Max(.67f, .5f * weight * Math.Min(scale.X, scale.Y) * MathF.Sqrt(sin * sin + cos * cos));
        var n = new Vector2(-direction.Y, direction.X) * radius;
        Polygon([start + n, end + n, end - n, start - n], color);
    }

    public void Bar(int color, float x, float y, float w, float h = 1)
    {
        var a = Map(x, y);
        var b = Map(x + w, y + h);
        var sent = false;
        CaptureRect(a, b, color, ref sent);
        if (sent) return;
        var left = (int)MathF.Floor(a.X);
        var top = (int)MathF.Floor(a.Y);
        var right = Math.Max(left + 1, (int)MathF.Round(b.X));
        var end = Math.Min(bottom, Math.Max(top + 1, (int)MathF.Round(b.Y)));
        for (var row = Math.Max(0, top); row < end; row++) Span(row, left, right, color);
    }

    public void Disc(int color, float x, float y, float r)
    {
        var center = Map(x, y);
        var radius = Math.Max(.75f, r * MathF.Sqrt(sin * sin + cos * cos) * Math.Min(scale.X, scale.Y));
        var sent = false;
        CaptureLight(center, radius, color, -1, ref sent);
        if (sent) return;
        for (var row = Math.Max(0, (int)(center.Y - radius)); row < Math.Min(bottom, center.Y + radius); row++)
        {
            var d = row + .5f - center.Y;
            var w = MathF.Sqrt(Math.Max(0, radius * radius - d * d));
            Span(row, (int)MathF.Round(center.X - w), (int)MathF.Round(center.X + w), color);
        }
    }

    public void Glow(int color, float x, float y, float radius, float amount)
    {
        var center = Map(x, y);
        var sent = false;
        CaptureLight(center, radius, color, amount, ref sent);
        if (sent) return;
        Surface.Glow(center.X, center.Y, Rgb.Hex(color).ToVector(),
            Math.Max(.85f, radius * Math.Min(scale.X, scale.Y)), amount);
    }

    // Thin, translucent horizontal strokes with fractional coverage. Both ends
    // and the row between two pixels can fade all the way to zero.
    public void Ripple(Vector3 color, float x, float y, float width, float opacity)
    {
        if (opacity <= 0 || width <= 0) return;
        var start = Map(x, y);
        var end = Map(x + width, y).X;
        var sent = false;
        CaptureRipple(start, end, color, opacity, ref sent);
        if (sent) return;
        var top = (int)MathF.Floor(start.Y);
        var fraction = start.Y - top;
        for (var col = (int)MathF.Floor(start.X); col < end; col++)
        {
            var amount = opacity * (Math.Min(end, col + 1) - Math.Max(start.X, col));
            Surface.Blend(col, top, color, amount * (1 - fraction));
            Surface.Blend(col, top + 1, color, amount * fraction);
        }
    }

    private void Span(int row, int left, int right, int color)
    {
        left = Math.Max(left, 0);
        right = Math.Min(right, pen.Width);
        if (right > left) Surface.Row(row)[left..right].Fill(Rgb.Hex(color).ToVector());
    }
}
