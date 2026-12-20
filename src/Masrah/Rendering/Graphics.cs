using System.Numerics;

namespace Masrah;

public enum PixelMode { Quadrants, HalfBlocks, Braille, Ascii, Sextants }

public readonly record struct Pixel(Vector2 UV, Vector2 Resolution, Vector2 Mouse, float Time, Vector3 Under);

public sealed partial class PixelSurface
{
    private ShaderPass? parallel;

    /// <summary>Run a shader in row-major order on the calling thread.</summary>
    public void Shader(Func<Pixel, Rgb> shader, float time = 0, Vector2 mouse = default)
        => ShadeRows(shader, time, mouse, 0, Height);

    /// <summary>Run independent, thread-safe pixel callbacks in parallel. Completes before returning.</summary>
    public void ParallelShader(Func<Pixel, Rgb> shader, float time = 0, Vector2 mouse = default)
    {
        // Keep small surfaces sequential and cap work even on many-core hosts.
        var workers = Math.Min(Math.Min(Environment.ProcessorCount, 4), Pixels.Length / 4096);
        if (workers < 2) Shader(shader, time, mouse);
        else (parallel ??= new ShaderPass(this)).Run(workers, shader, time, mouse);
    }

    private void ShadeRows(Func<Pixel, Rgb> shader, float time, Vector2 mouse, int first, int end)
    {
        var resolution = new Vector2(Width, Height);
        for (var y = first; y < end; y++)
        {
            var row = Row(y);
            var v = (y + 0.5f) / resolution.Y;
            for (var x = 0; x < row.Length; x++)
            {
                var uv = new Vector2((x + 0.5f) / resolution.X, v);
                row[x] = shader(new(uv, resolution, mouse, time, row[x])).ToVector();
            }
        }
    }

    /// <summary>Inverse texture mapping with transparency outside the transformed bounds.</summary>
    public void Blit(RgbImage image, Matrix3x2 transform, float opacity = 1)
    {
        if (!Matrix3x2.Invert(transform, out var inverse)) return;
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                var p = Vector2.Transform(new Vector2(x + 0.5f, y + 0.5f), inverse);
                if (p.X < 0 || p.Y < 0 || p.X >= image.Width || p.Y >= image.Height) continue;
                Blend(x, y, image.Sample((p.X - 0.5f) / Math.Max(1, image.Width - 1),
                    (p.Y - 0.5f) / Math.Max(1, image.Height - 1)), opacity);
            }
    }
}

public sealed partial class Sketch
{
    public void Line(Vector2 a, Vector2 b, Rgb color, float width = 1, float opacity = 1) =>
        Capsule(a.X, a.Y, b.X, b.Y, width * 0.5f, color.ToVector(), opacity);

    public void Path(ReadOnlySpan<Vector2> points, Rgb color, float width = 1, bool closed = false, Matrix3x2? transform = null)
    {
        if (points.Length < 2) return;
        var matrix = transform ?? Matrix3x2.Identity;
        var first = Vector2.Transform(points[0], matrix);
        var last = first;
        for (var i = 1; i < points.Length; i++)
        {
            var next = Vector2.Transform(points[i], matrix);
            Line(last, next, color, width);
            last = next;
        }
        if (closed) Line(last, first, color, width);
    }

    public void Bezier(Vector2 start, Vector2 a, Vector2 b, Vector2 end, Rgb color, float width = 1)
    {
        var steps = Math.Clamp((int)((Vector2.Distance(start, a) + Vector2.Distance(a, b) + Vector2.Distance(b, end)) / 2), 8, 256);
        var last = start;
        for (var i = 1; i <= steps; i++)
        {
            var t = (float)i / steps;
            var u = 1 - t;
            var next = u * u * u * start + 3 * u * u * t * a + 3 * u * t * t * b + t * t * t * end;
            Line(last, next, color, width);
            last = next;
        }
    }

    /// <summary>Fill a polygon using the even-odd rule. Vertices can be in either winding order.</summary>
    public void Polygon(ReadOnlySpan<Vector2> vertices, Rgb color, float opacity = 1)
    {
        if (vertices.Length < 3 || opacity <= 0) return;
        // A fish fin or a window may cover only a handful of rows in a tall
        // native picture. Only intersect edges on scanlines it can reach.
        float minY = Height, maxY = 0;
        foreach (var point in vertices)
        {
            minY = MathF.Min(minY, point.Y);
            maxY = MathF.Max(maxY, point.Y);
        }
        int first = (int)MathF.Max(0, minY);
        int last = (int)MathF.Ceiling(MathF.Min(Height, maxY));
        var ink = color.ToVector();
        Span<float> crossings = vertices.Length <= 256 ? stackalloc float[vertices.Length] : new float[vertices.Length];
        for (var y = first; y < last; y++)
        {
            var row = y + 0.5f;
            var count = 0;
            var prev = vertices[^1];
            foreach (var p in vertices)
            {
                if ((prev.Y > row) != (p.Y > row))
                    crossings[count++] = prev.X + (row - prev.Y) * (p.X - prev.X) / (p.Y - prev.Y);
                prev = p;
            }
            crossings[..count].Sort();
            for (var j = 0; j + 1 < count; j += 2)
            {
                var start = Math.Clamp((int)MathF.Ceiling(crossings[j] - 0.5f), 0, Width);
                var end = Math.Clamp((int)MathF.Ceiling(crossings[j + 1] - 0.5f), 0, Width);
                if (start >= end) continue;
                if (opacity >= 1) Surface.Row(y)[start..end].Fill(ink);
                else for (var x = start; x < end; x++) Surface.Blend(x, y, ink, opacity);
            }
        }
    }
}

/// <summary>Small cell sprite. Unmapped characters in the artwork remain transparent.</summary>
public sealed class Sprite
{
    private readonly Canvas tile;
    public int Width => tile.Width;
    public int Height => tile.Height;

    public Sprite(IEnumerable<string> art, IReadOnlyDictionary<char, Cell> colors)
    {
        var rows = art.ToArray();
        tile = new Canvas(rows.Length == 0 ? 1 : rows.Max(r => r.Length), rows.Length);
        tile.ClearTransparent();
        for (var y = 0; y < rows.Length; y++)
            for (var x = 0; x < rows[y].Length; x++)
                if (colors.TryGetValue(rows[y][x], out var cell)) tile.Cells[y * Width + x] = cell;
    }

    public void Draw(Canvas target, int x, int y, double opacity = 1) => target.Blit(tile, x, y, opacity);
}
