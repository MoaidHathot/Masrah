using System.Numerics;

namespace Masrah.Creative;

public enum BlendMode { Normal, Multiply, Screen, Add, Difference, Overlay }

public static class Brushes
{
    public static Vector3 Blend(Vector3 under, Vector3 over, BlendMode mode, float opacity = 1)
    {
        static float Overlay(float a, float b) => a < .5f ? 2 * a * b : 1 - 2 * (1 - a) * (1 - b);
        var color = mode switch
        {
            BlendMode.Multiply => under * over,
            BlendMode.Screen => Vector3.One - (Vector3.One - under) * (Vector3.One - over),
            BlendMode.Add => under + over,
            BlendMode.Difference => Vector3.Abs(under - over),
            BlendMode.Overlay => new(Overlay(under.X, over.X), Overlay(under.Y, over.Y), Overlay(under.Z, over.Z)),
            _ => over
        };
        return Vector3.Lerp(under, Vector3.Clamp(color, Vector3.Zero, Vector3.One), Math.Clamp(opacity, 0, 1));
    }

    public static Vector3 Gradient(Vector3[,] mesh, Vector2 uv)
    {
        int rows = mesh.GetLength(0), columns = mesh.GetLength(1);
        if (rows < 2 || columns < 2) throw new ArgumentException("Provide at least two rows and two columns.", nameof(mesh));
        var p = Vector2.Clamp(uv, Vector2.Zero, Vector2.One) * new Vector2(columns - 1, rows - 1);
        int x = Math.Min(columns - 2, (int)p.X), y = Math.Min(rows - 2, (int)p.Y);
        return Vector3.Lerp(Vector3.Lerp(mesh[y,x], mesh[y,x + 1], p.X - x),
            Vector3.Lerp(mesh[y + 1,x], mesh[y + 1,x + 1], p.X - x), p.Y - y);
    }

    public static Vector3 Tile(RgbImage image, Vector2 uv) => image.Sample(uv.X - MathF.Floor(uv.X), uv.Y - MathF.Floor(uv.Y));

    public static float Noise(Vector2 point, uint seed = 0)
    {
        float At(int x, int y)
        {
            uint h = unchecked((uint)x * 0x85ebca6b + (uint)y * 0xc2b2ae35 + seed);
            h = unchecked((h ^ h >> 16) * 0x7feb352d);
            return (h ^ h >> 15) / (float)uint.MaxValue;
        }
        int x = (int)MathF.Floor(point.X), y = (int)MathF.Floor(point.Y);
        var f = point - new Vector2(x, y);
        f = f * f * (new Vector2(3) - 2 * f);
        return float.Lerp(float.Lerp(At(x,y), At(x+1,y), f.X), float.Lerp(At(x,y+1), At(x+1,y+1), f.X), f.Y);
    }

    /// <summary>Negative distances fill the shape. Coordinates and feather width are in pixels.</summary>
    public static void DistanceField(this PixelSurface target, Func<Vector2, float> distance,
        Func<Vector2, Vector3> paint, BlendMode mode = BlendMode.Normal, float feather = 1)
    {
        if (!(feather > 0)) throw new ArgumentOutOfRangeException(nameof(feather));
        for (int y = 0; y < target.Height; y++)
        for (int x = 0; x < target.Width; x++)
        {
            var p = new Vector2(x + .5f, y + .5f);
            float coverage = .5f - distance(p) / feather;
            if (coverage <= 0) continue;
            ref var pixel = ref target.Pixels[y * target.Width + x];
            pixel = Blend(pixel, paint(p), mode, coverage);
        }
    }

    /// <summary>Trace a point light against a scene distance field, stopping at the first blocker.</summary>
    public static float PointLight(Vector2 point, Vector2 light, float radius, Func<Vector2, float> blockers)
    {
        var delta = light - point;
        float length = delta.Length();
        if (length >= radius) return 0;
        if (length < .001f) return 1;
        float t = .25f;
        for (int i = 0; i < 64 && t < length; i++)
        {
            float step = blockers(point + delta * (t / length));
            if (step < .01f) return 0;
            t += step;
        }
        return MathF.Pow(1 - length / radius, 2);
    }
}

/// <summary>A regular grid of RGB sprites. Negative map entries leave existing pixels untouched.</summary>
public sealed class TileAtlas
{
    private readonly RgbImage sheet;
    public int Width { get; }
    public int Height { get; }
    public int Count => sheet.Width / Width * (sheet.Height / Height);
    public TileAtlas(RgbImage sheet, int width, int height)
    {
        if (width <= 0 || height <= 0 || sheet.Width % width != 0 || sheet.Height % height != 0)
            throw new ArgumentException("Expected complete tiles.");
        (this.sheet, Width, Height) = (sheet, width, height);
    }
    public void Draw(PixelSurface target, int tile, int x, int y, Rgb? transparent = null)
    {
        if ((uint)tile >= Count) throw new ArgumentOutOfRangeException(nameof(tile));
        int cols = sheet.Width / Width, left = (tile % cols) * Width, top = tile / cols * Height;
        for (int row = 0; row < Height; row++)
        for (int col = 0; col < Width; col++)
        {
            var pixel = sheet.GetPixel(left + col, top + row);
            if (pixel != transparent) target.SetPixel(x + col, y + row, pixel);
        }
    }
    public void Map(PixelSurface target, int[,] tiles, int x = 0, int y = 0, Rgb? transparent = null)
    {
        for (int row = 0; row < tiles.GetLength(0); row++)
        for (int col = 0; col < tiles.GetLength(1); col++)
        {
            int left = x + col * Width, top = y + row * Height;
            if (tiles[row,col] >= 0 && left > -Width && top > -Height && left < target.Width && top < target.Height)
                Draw(target, tiles[row,col], left, top, transparent);
        }
    }
}
