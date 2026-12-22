using System.Numerics;

namespace Masrah;

/// <summary>Position is the world point at the center of the viewport. Angles are radians.</summary>
public sealed class Camera2D
{
    private float zoom = 1;
    public Vector2 Position { get; set; }
    public float Rotation { get; set; }
    public float Zoom
    {
        get => zoom;
        set => zoom = float.IsFinite(value) && value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }
    public void Pan(float dx, float dy) => Position += new Vector2(dx, dy);
    public void ZoomAt(Vector2 worldPoint, float factor)
    {
        Zoom *= factor;
        Position += (worldPoint - Position) * (1 - 1 / factor);
    }
}

public readonly record struct Brush2D(Rgb Start, Rgb End, Vector2 From, Vector2 To, bool Radial = false)
{
    public static implicit operator Brush2D(Rgb color) => new(color, color, default, default);
    public static Brush2D Linear(Vector2 a, Vector2 b, Rgb from, Rgb to) => new(from, to, a, b);
    public static Brush2D RadialGradient(Vector2 center, float radius, Rgb from, Rgb to) => new(from, to, center, center + new Vector2(radius, 0), true);
    internal Vector3 Sample(Vector2 point)
    {
        if (Start == End) return Start.ToVector();
        var d = To - From;
        var t = Radial ? Vector2.Distance(point, From) / d.Length() : Vector2.Dot(point - From, d) / d.LengthSquared();
        return Vector3.Lerp(Start.ToVector(), End.ToVector(), float.IsFinite(t) ? Math.Clamp(t, 0, 1) : 0);
    }
}

/// <summary>Affine world coordinates over a PixelSurface. Pixel coordinates have their origin at the upper left.</summary>
public sealed class Drawing2D(PixelSurface surface, CellPixels? cellSize = null)
{
    private readonly CellPixels samples = new(2, 4);
    /// <summary>Use the current artwork's actual sample pitch for cell hit testing.</summary>
    public Drawing2D(ArtworkLayer layer) : this(layer.Surface) => samples = layer.Samples;
    private Matrix3x2 transform = Matrix3x2.Identity, inverse = Matrix3x2.Identity;
    private readonly List<Vector2[]> clips = [];
    public PixelSurface Surface => surface;
    public Matrix3x2 Transform
    {
        get => transform;
        set
        {
            if (!Matrix3x2.Invert(value, out var inv) || !float.IsFinite(inv.M11 + inv.M12 + inv.M21 + inv.M22 + inv.M31 + inv.M32))
                throw new ArgumentException("Expected a finite, invertible transform.", nameof(value));
            transform = value;
            inverse = inv;
        }
    }
    public void ViewBox(float x, float y, float width, float height, ImageFit fit = ImageFit.Contain, Camera2D? camera = null)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        var scale = new Vector2(surface.Width / width, surface.Height / height);
        if (fit is not (ImageFit.Stretch or ImageFit.FastStretch))
        {
            var aspect = cellSize is { IsValid: true } size ? size.Height / (2f * size.Width) : 1;
            var uniform = fit == ImageFit.Cover ? Math.Max(scale.X, scale.Y * aspect) : Math.Min(scale.X, scale.Y * aspect);
            scale = new(uniform, uniform / aspect);
        }
        var center = camera?.Position ?? new Vector2(x + width / 2, y + height / 2);
        Transform = Matrix3x2.CreateTranslation(-center) * Matrix3x2.CreateRotation(-(camera?.Rotation ?? 0))
            * Matrix3x2.CreateScale(scale * (camera?.Zoom ?? 1)) * Matrix3x2.CreateTranslation(surface.Width * .5f, surface.Height * .5f);
    }
    public void Translate(float x, float y) => Transform = Matrix3x2.CreateTranslation(x, y) * transform;
    public void Scale(float size) => Scale(size, size);
    public void Scale(float x, float y) => Transform = Matrix3x2.CreateScale(x, y) * transform;
    public void Rotate(float angle) => Transform = Matrix3x2.CreateRotation(angle) * transform;
    public State Save() => new(this, transform, clips.Count);
    public readonly ref struct State
    {
        private readonly Drawing2D owner;
        private readonly Matrix3x2 matrix;
        private readonly int depth;
        internal State(Drawing2D context, Matrix3x2 value, int count) => (owner, matrix, depth) = (context, value, count);
        public void Dispose()
        {
            owner.Transform = matrix;
            owner.clips.RemoveRange(depth, owner.clips.Count - depth);
        }
    }
    public Vector2 ToPixel(Vector2 world) => Vector2.Transform(world, transform);
    public Vector2 ToWorld(Vector2 pixel) => Vector2.Transform(pixel, inverse);
    /// <summary>Use the same cell-to-world projection for drawing and pointer picking,
    /// independent of the actual sampling density selected for this frame.</summary>
    public void Viewport(ImageViewport view, int worldWidth, int worldHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(worldWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(worldHeight);
        double sx = surface.Width / (double)view.Area.Width, sy = surface.Height / (double)view.Area.Height;
        Transform = Matrix3x2.CreateScale((float)(view.Width * sx / worldWidth), (float)(view.Height * sy / worldHeight)) *
            Matrix3x2.CreateTranslation((float)((view.Left - view.Area.X) * sx), (float)((view.Top - view.Area.Y) * sy));
    }
    public Vector2 FromCell(int x, int y) => ToWorld(new((x + .5f) * samples.Width, (y + .5f) * samples.Height));
    public bool HitCircle(Vector2 pixel, Vector2 center, float radius) => Visible(pixel) && Vector2.DistanceSquared(ToWorld(pixel), center) <= radius * radius;
    public bool HitPath(Vector2 pixel, ReadOnlySpan<Vector2> path) => Visible(pixel) && Inside(path, ToWorld(pixel));
    public void Clip(ReadOnlySpan<Vector2> path)
    {
        var points = path.ToArray();
        for (var i = 0; i < points.Length; i++) points[i] = ToPixel(points[i]);
        clips.Add(points);
    }
    private bool Visible(Vector2 pixel)
    {
        foreach (var clip in clips) if (!Inside(clip, pixel)) return false;
        return true;
    }
    private static bool Inside(ReadOnlySpan<Vector2> path, Vector2 p)
    {
        if (path.Length < 3) return false;
        var odd = false;
        var a = path[^1];
        foreach (var b in path)
        {
            if (a.Y > p.Y != b.Y > p.Y && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) odd = !odd;
            a = b;
        }
        return odd;
    }
    public void FillCircle(float x, float y, float radius, Brush2D brush, float opacity = 1)
        => Paint([], new(x, y), new(x, y), radius, brush, opacity, false);
    public void Glow(float x, float y, float radius, Rgb color, float intensity = 1)
        => Paint([], new(x, y), new(x, y), radius, color, intensity, true);
    public void Fill(ReadOnlySpan<Vector2> path, Brush2D brush, float opacity = 1)
    {
        if (path.Length < 3) return;
        var min = path[0];
        var max = min;
        foreach (var point in path) { min = Vector2.Min(min, point); max = Vector2.Max(max, point); }
        Paint(path, min, max, 0, brush, opacity, false);
    }
    public void Stroke(ReadOnlySpan<Vector2> path, Brush2D brush, float width = 1, bool closed = false, float dash = 0, float opacity = 1)
    {
        if (path.Length < 2 || width <= 0) return;
        for (var i = 1; i < path.Length + (closed ? 1 : 0); i++)
            Paint([], path[i - 1], path[i % path.Length], width / 2, brush, opacity, false, dash);
    }
    private void Paint(ReadOnlySpan<Vector2> path, Vector2 a, Vector2 b, float radius, Brush2D brush, float opacity, bool glow, float dash = 0)
    {
        if (opacity <= 0 || path.IsEmpty && radius <= 0) return;
        var min = Vector2.Min(a, b) - new Vector2(radius);
        var max = Vector2.Max(a, b) + new Vector2(radius);
        var u = ToPixel(min);
        var v = ToPixel(max);
        var w = ToPixel(new(min.X, max.Y));
        var z = ToPixel(new(max.X, min.Y));
        var lo = Vector2.Max(Vector2.Zero, Vector2.Min(Vector2.Min(u, v), Vector2.Min(w, z)));
        var hi = Vector2.Min(new(surface.Width, surface.Height), Vector2.Max(Vector2.Max(u, v), Vector2.Max(w, z)));
        var ab = b - a;
        var length2 = ab.LengthSquared();
        for (var y = (int)lo.Y; y < hi.Y; y++)
            for (var x = (int)lo.X; x < hi.X; x++)
            {
                var pixel = new Vector2(x + .5f, y + .5f);
                if (!Visible(pixel)) continue;
                var point = ToWorld(pixel);
                if (path.IsEmpty)
                {
                    var t = length2 > 0 ? Math.Clamp(Vector2.Dot(point - a, ab) / length2, 0, 1) : 0;
                    if (dash > 0 && (int)(t * MathF.Sqrt(length2) / dash) % 2 != 0) continue;
                    var d = Vector2.DistanceSquared(point, a + t * ab) / (radius * radius);
                    if (d > 1) continue;
                    if (glow) { surface.Add(x, y, brush.Sample(point) * (opacity * (1 - d) * (1 - d))); continue; }
                }
                else if (!Inside(path, point)) continue;
                surface.Blend(x, y, brush.Sample(point), Math.Min(1, opacity));
            }
    }
}

public sealed partial class Frame
{
    public void Draw2D(Rect area, Action<Drawing2D> draw, PixelMode mode = PixelMode.Quadrants)
    {
        if (area.IsEmpty) return;
        if (stage.AdaptiveArtwork && mode == PixelMode.Quadrants)
        {
            var layer = Artwork(area);
            draw(layer.Native ? new(layer) : new(layer.Surface, CellSize));
            layer.Present();
            return;
        }
        var target = Surface(area.Width, area.Height);
        draw(new(target, CellSize));
        target.Present(Canvas, area.X, area.Y, Theme.Background, mode);
    }
}
