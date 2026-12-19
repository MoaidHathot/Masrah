using System.Numerics;

namespace Masrah;

// Renders at two samples across and four down each cell. Adaptive quadrant blocks
// preserve sharp silhouettes; ordinary half blocks handle smooth areas.
public sealed partial class PixelSurface(int columns, int rows)
{
    private const string Blocks = " ▘▝▀▖▌▞▛▗▚▐▜▄▙▟█";
    public int Columns { get; } = Math.Max(1, columns);
    public int Rows { get; } = Math.Max(1, rows);
    public int Width => Columns * 2;
    public int Height => Rows * 4;
    public Vector3[] Pixels { get; } = new Vector3[checked(Math.Max(1, columns) * Math.Max(1, rows) * 8)];
    private float[]? depth;
    public float[] Depth
    {
        get
        {
            if (depth is null)
            {
                depth = new float[Pixels.Length];
                Array.Fill(depth, float.PositiveInfinity);
            }
            return depth;
        }
    }
    public Span<Vector3> Row(int y) => Pixels.AsSpan(checked(Width * y), Width);
    public static Vector3 Color(Rgb color) => color.ToVector();
    public void SetPixel(int x, int y, Rgb color) => Blend(x, y, color.ToVector(), 1);

    public void Clear(Vector3 color)
    {
        Array.Fill(Pixels, color);
        if (depth is not null) Array.Fill(depth, float.PositiveInfinity);
    }

    public void Blend(int x, int y, Vector3 color, float alpha)
    {
        if ((uint)x >= Width || (uint)y >= Height || alpha <= 0)
            return;
        var index = y * Width + x;
        Pixels[index] = alpha >= 1 ? color : Vector3.Lerp(Pixels[index], color, alpha);
    }

    public void Add(int x, int y, Vector3 color)
    {
        if ((uint)x >= Width || (uint)y >= Height)
            return;
        Pixels[y * Width + x] += color;
    }

    public void Glow(float x, float y, Vector3 color, float radius, float intensity, float depth = 0)
    {
        if (radius <= 0) return;
        var bound = (int)MathF.Ceiling(radius * 2.2f);
        for (var py = Math.Max(0, (int)y - bound); py <= Math.Min(Height - 1, (int)y + bound); py++)
            for (var px = Math.Max(0, (int)x - bound); px <= Math.Min(Width - 1, (int)x + bound); px++)
            {
                if (this.depth is { } z && depth > z[py * Width + px] + 0.08f) continue;
                var dx = px + 0.5f - x;
                var dy = py + 0.5f - y;
                Pixels[py * Width + px] += color * (MathF.Exp(-(dx * dx + dy * dy) / (radius * radius)) * intensity);
            }
    }

    public void Present(Canvas canvas, int x, int y, Rgb paper, PixelMode mode = PixelMode.Quadrants)
    {
        var target = canvas.Clip.Intersect(new Rect(x, y, Columns, Rows));
        if (target.IsEmpty) return;
        canvas.PreparePixels(target);
        if (canvas.Ascii || canvas.Monochrome) mode = PixelMode.Ascii;
        if (mode == PixelMode.Sextants)
        {
            PresentSextants(canvas, target, x, y);
            return;
        }
        var paperColor = paper.ToVector();
        Span<Vector3> quadrants = stackalloc Vector3[4];
        for (var row = target.Y - y; row < target.Bottom - y; row++)
            for (var col = target.X - x; col < target.Right - x; col++)
            {
                if (mode == PixelMode.Braille)
                {
                    var dots = Braille(col, row, paperColor, out var ink);
                    canvas.SetPixelCell(x + col, y + row, dots == 0 ? ' ' : (char)(0x2800 + dots), ToRgb(ink), paper);
                    continue;
                }
                var index = row * 4 * Width + col * 2;
                quadrants[0] = (Pixels[index] + Pixels[index + Width]) * 0.5f;
                quadrants[1] = (Pixels[index + 1] + Pixels[index + Width + 1]) * 0.5f;
                index += Width * 2;
                quadrants[2] = (Pixels[index] + Pixels[index + Width]) * 0.5f;
                quadrants[3] = (Pixels[index + 1] + Pixels[index + Width + 1]) * 0.5f;
                if (mode == PixelMode.Ascii)
                {
                    var average = (quadrants[0] + quadrants[1] + quadrants[2] + quadrants[3]) * 0.25f;
                    var brightness = Vector3.Dot(average, new Vector3(0.2126f, 0.7152f, 0.0722f));
                    var glyph = " .:-=+*#%@"[Math.Clamp((int)(brightness * 13), 0, 9)];
                    canvas.SetPixelCell(x + col, y + row, glyph, ToRgb(average * 1.4f), paper);
                    continue;
                }
                // The first partition is always the two horizontal halves. Most
                // gradients stop here and never need the general mask fitter.
                var mask = 3;
                var front = (quadrants[0] + quadrants[1]) * 0.5f;
                var back = (quadrants[2] + quadrants[3]) * 0.5f;
                var error = mode == PixelMode.HalfBlocks ? 0 :
                    Vector3.DistanceSquared(quadrants[0], front) + Vector3.DistanceSquared(quadrants[1], front) +
                    Vector3.DistanceSquared(quadrants[2], back) + Vector3.DistanceSquared(quadrants[3], back);
                for (var candidate = 1; candidate < 8; candidate++)
                {
                    // Quiet gradients do not need changing quadrant partitions.
                    if (error < 0.0025f) break;
                    if (candidate == 3) continue;
                    var next = Fit(quadrants, candidate, out var foreground, out var background);
                    if (next >= error * 0.92f) continue;
                    (mask, error, front, back) = (candidate, next, foreground, background);
                }
                var fg = ToRgb(front);
                var bg = ToRgb(back);
                canvas.SetPixelCell(x + col, y + row, fg == bg ? ' ' : Blocks[mask], fg, bg);
            }
    }

    private int Braille(int x, int y, Vector3 paper, out Vector3 ink)
    {
        ReadOnlySpan<byte> bits = [1, 8, 2, 16, 4, 32, 64, 128];
        var dots = 0;
        var count = 0;
        ink = default;
        for (var i = 0; i < 8; i++)
        {
            var pixel = Pixels[(y * 4 + i / 2) * Width + x * 2 + i % 2];
            if (Vector3.DistanceSquared(pixel, paper) < 0.035f) continue;
            dots |= bits[i];
            ink += pixel;
            count++;
        }
        ink /= Math.Max(1, count);
        return dots;
    }

    private static float Fit(ReadOnlySpan<Vector3> colors, int mask, out Vector3 foreground, out Vector3 background)
    {
        // Complementary masks have the same error. Mask 3 is already evaluated
        // in Present. Specialize the six remaining partitions rather than doing
        // two bit tests per quadrant per candidate. Keep the original sum order.
        var a = colors[0]; var b = colors[1]; var c = colors[2]; var d = colors[3];
        static float D(Vector3 pixel, Vector3 center) => Vector3.DistanceSquared(pixel, center);
        switch (mask)
        {
            case 1:
                foreground = a; background = (b + c + d) / 3;
                return D(b, background) + D(c, background) + D(d, background);
            case 2:
                foreground = b; background = (a + c + d) / 3;
                return D(a, background) + D(c, background) + D(d, background);
            case 4:
                foreground = c; background = (a + b + d) / 3;
                return D(a, background) + D(b, background) + D(d, background);
            case 5:
                foreground = (a + c) * .5f; background = (b + d) * .5f;
                return D(a, foreground) + D(b, background) + D(c, foreground) + D(d, background);
            case 6:
                foreground = (b + c) * .5f; background = (a + d) * .5f;
                return D(a, background) + D(b, foreground) + D(c, foreground) + D(d, background);
            case 7:
                foreground = (a + b + c) / 3; background = d;
                return D(a, foreground) + D(b, foreground) + D(c, foreground);
            default: throw new ArgumentOutOfRangeException(nameof(mask));
        }
    }

    // Tiny changes in dark gradients do not need a new escape sequence.
    private static Rgb ToRgb(Vector3 color)
    {
        static byte Channel(float value) => (byte)(Math.Clamp((int)(value * 127.5f), 0, 127) * 2);
        return new Rgb(Channel(color.X), Channel(color.Y), Channel(color.Z));
    }
}

// Anti-aliased signed-distance shapes over a PixelSurface, in subpixel coordinates.
public sealed partial class Sketch(PixelSurface surface)
{
    public PixelSurface Surface { get; } = surface;
    public int Width => Surface.Width;
    public int Height => Surface.Height;

    public void Circle(float cx, float cy, float radius, Vector3 color, float alpha = 1)
        => Shape(cx - radius, cy - radius, cx + radius, cy + radius, color, alpha,
            (x, y) => MathF.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - radius);

    public void Ellipse(float cx, float cy, float rx, float ry, Vector3 color, float alpha = 1)
        => Shape(cx - rx, cy - ry, cx + rx, cy + ry, color, alpha, (x, y) =>
        {
            var nx = (x - cx) / rx;
            var ny = (y - cy) / ry;
            var length = MathF.Sqrt(nx * nx + ny * ny);
            return (length - 1) * MathF.Min(rx, ry);
        });

    public void RoundRect(float x0, float y0, float x1, float y1, float radius, Vector3 color, float alpha = 1)
    {
        var cx = (x0 + x1) / 2;
        var cy = (y0 + y1) / 2;
        var hx = (x1 - x0) / 2 - radius;
        var hy = (y1 - y0) / 2 - radius;
        Shape(x0, y0, x1, y1, color, alpha, (x, y) =>
        {
            var qx = MathF.Abs(x - cx) - hx;
            var qy = MathF.Abs(y - cy) - hy;
            var outside = MathF.Sqrt(MathF.Max(qx, 0) * MathF.Max(qx, 0) + MathF.Max(qy, 0) * MathF.Max(qy, 0));
            return outside + MathF.Min(MathF.Max(qx, qy), 0) - radius;
        });
    }

    public void Capsule(float ax, float ay, float bx, float by, float radius, Vector3 color, float alpha = 1)
    {
        var dx = bx - ax;
        var dy = by - ay;
        var lengthSquared = MathF.Max(1e-5f, dx * dx + dy * dy);
        Shape(MathF.Min(ax, bx) - radius, MathF.Min(ay, by) - radius, MathF.Max(ax, bx) + radius,
            MathF.Max(ay, by) + radius, color, alpha, (x, y) =>
            {
                var t = Math.Clamp(((x - ax) * dx + (y - ay) * dy) / lengthSquared, 0, 1);
                var px = ax + dx * t - x;
                var py = ay + dy * t - y;
                return MathF.Sqrt(px * px + py * py) - radius;
            });
    }

    public void Ring(float cx, float cy, float radius, float thickness, Vector3 color, float alpha = 1)
        => Shape(cx - radius - thickness, cy - radius - thickness, cx + radius + thickness, cy + radius + thickness,
            color, alpha, (x, y) => MathF.Abs(MathF.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - radius) - thickness / 2);

    // An arc of a circle between two angles (radians, 0 = right, clockwise in screen space).
    public void Arc(float cx, float cy, float radius, float from, float to, float thickness, Vector3 color, float alpha = 1)
        => Shape(cx - radius - thickness, cy - radius - thickness, cx + radius + thickness, cy + radius + thickness,
            color, alpha, (x, y) =>
            {
                var angle = MathF.Atan2(y - cy, x - cx);
                if (angle < from) angle += MathF.Tau;
                var inside = angle >= from && angle <= to;
                var distance = MathF.Abs(MathF.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - radius) - thickness / 2;
                return inside ? distance : 99;
            });

    public void Triangle(float ax, float ay, float bx, float by, float cx, float cy, Vector3 color, float alpha = 1)
        => Shape(MathF.Min(ax, MathF.Min(bx, cx)), MathF.Min(ay, MathF.Min(by, cy)), MathF.Max(ax, MathF.Max(bx, cx)),
            MathF.Max(ay, MathF.Max(by, cy)), color, alpha, (x, y) =>
            {
                var e0 = Edge(x, y, ax, ay, bx, by);
                var e1 = Edge(x, y, bx, by, cx, cy);
                var e2 = Edge(x, y, cx, cy, ax, ay);
                return MathF.Max(e0, MathF.Max(e1, e2));
            });

    private static float Edge(float x, float y, float ax, float ay, float bx, float by)
    {
        var dx = bx - ax;
        var dy = by - ay;
        var length = MathF.Max(1e-5f, MathF.Sqrt(dx * dx + dy * dy));
        return ((x - ax) * dy - (y - ay) * dx) / length;
    }

    // An ellipse whose color varies per pixel (gradients, rim light, shading).
    public void EllipseShaded(float cx, float cy, float rx, float ry, Func<float, float, Vector3> color, float alpha = 1)
    {
        var left = Math.Max(0, (int)MathF.Floor(cx - rx) - 1);
        var top = Math.Max(0, (int)MathF.Floor(cy - ry) - 1);
        var right = Math.Min(Width - 1, (int)MathF.Ceiling(cx + rx) + 1);
        var bottom = Math.Min(Height - 1, (int)MathF.Ceiling(cy + ry) + 1);
        for (var y = top; y <= bottom; y++)
            for (var x = left; x <= right; x++)
            {
                var nx = (x + 0.5f - cx) / rx;
                var ny = (y + 0.5f - cy) / ry;
                var d = (MathF.Sqrt(nx * nx + ny * ny) - 1) * MathF.Min(rx, ry);
                var coverage = Math.Clamp(0.5f - d, 0, 1);
                if (coverage > 0)
                    Surface.Blend(x, y, color(nx, ny), coverage * alpha);
            }
    }

    // Coverage is evaluated at the pixel center with a one-pixel smooth edge.
    private void Shape(float x0, float y0, float x1, float y1, Vector3 color, float alpha, Func<float, float, float> distance)
    {
        if (alpha <= 0)
            return;
        var left = Math.Max(0, (int)MathF.Floor(x0) - 1);
        var top = Math.Max(0, (int)MathF.Floor(y0) - 1);
        var right = Math.Min(Width - 1, (int)MathF.Ceiling(x1) + 1);
        var bottom = Math.Min(Height - 1, (int)MathF.Ceiling(y1) + 1);
        for (var y = top; y <= bottom; y++)
            for (var x = left; x <= right; x++)
            {
                var d = distance(x + 0.5f, y + 0.5f);
                var coverage = Math.Clamp(0.5f - d, 0, 1);
                if (coverage > 0)
                    Surface.Blend(x, y, color, coverage * alpha);
            }
    }
}
