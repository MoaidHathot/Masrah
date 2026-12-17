using System.Numerics;
using System.Runtime.CompilerServices;

namespace Masrah;

public static class BlockImage
{
    // Weak keys let a stream of short-lived thumbnails be collected immediately.
    private readonly record struct Key(int W, int H, bool Ascii, Rgb Paper, ImageFit Fit, float Radius);
    private static readonly ConditionalWeakTable<RgbImage, Dictionary<Key, Cell[]>> Cache = new();

    public static void Draw(Canvas canvas, Rect area, RgbImage image, Rgb paper,
        ImageFit fit = ImageFit.Cover, float cornerRadius = 0)
    {
        if (area.IsEmpty || area.Intersect(canvas.Clip).IsEmpty) return;
        var key = new Key(area.Width, area.Height, canvas.Ascii, paper, fit, cornerRadius);
        if (area.Width > 2048 || area.Height > 1024) throw new ArgumentOutOfRangeException(nameof(area));
        var cache = Cache.GetOrCreateValue(image);
        Cell[] cells;
        lock (cache)
        {
            if (!cache.TryGetValue(key, out cells!))
            {
                var surface = new PixelSurface(area.Width, area.Height);
                var scaled = image.Resize(surface.Width, surface.Height, fit, paper);
                var radius = Math.Min(cornerRadius * 2, Math.Min(surface.Width, surface.Height) * 0.5f);
                for (var i = 0; i < surface.Pixels.Length; i++)
                {
                    var x = i % surface.Width;
                    var y = i / surface.Width;
                    var pixel = scaled.GetPixel(x, y).ToVector();
                    if (radius > 0)
                    {
                        var dx = Math.Max(0, radius - Math.Min(x, surface.Width - x - 1) - 0.5f);
                        var dy = Math.Max(0, radius - Math.Min(y, surface.Height - y - 1) - 0.5f);
                        pixel = Vector3.Lerp(paper.ToVector(), pixel, Math.Clamp(radius - MathF.Sqrt(dx * dx + dy * dy) + 0.5f, 0, 1));
                    }
                    surface.Pixels[i] = pixel;
                }
                var sprite = new Canvas(area.Width, area.Height) { Ascii = canvas.Ascii };
                surface.Present(sprite, 0, 0, paper);
                cells = sprite.Cells;
                if (cache.Count >= 6) cache.Clear();
                if (cells.Length <= 65_536) cache[key] = cells;
            }
        }
        for (var row = 0; row < area.Height; row++)
        for (var col = 0; col < area.Width; col++)
        {
            var cell = cells[row * area.Width + col];
            canvas.Set(area.X + col, area.Y + row, cell.Glyph, cell.Foreground, cell.Background);
        }
    }
}
