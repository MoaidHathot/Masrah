using System.Numerics;

namespace Masrah;

public sealed partial class PixelSurface
{
    private Vector3[]? horizontal;

    /// <summary>Separable box blur of highlights, added back to the original surface.</summary>
    public void Bloom(int radius = 3, float threshold = 0.65f, float intensity = 0.7f)
    {
        if (radius < 1 || intensity <= 0) return;
        radius = Math.Min(radius, Math.Max(Width, Height));
        horizontal ??= new Vector3[Pixels.Length];
        var scale = 1f / (2 * radius + 1);
        var cutoff = new Vector3(threshold);
        for (var y = 0; y < Height; y++)
        {
            var sum = Vector3.Zero;
            for (var x = -radius; x < Width; x++)
            {
                if (x + radius < Width) sum += Vector3.Max(Vector3.Zero, Pixels[y * Width + x + radius] - cutoff);
                if (x > radius) sum -= Vector3.Max(Vector3.Zero, Pixels[y * Width + x - radius - 1] - cutoff);
                if (x >= 0) horizontal[y * Width + x] = sum * scale;
            }
        }
        for (var x = 0; x < Width; x++)
        {
            var sum = Vector3.Zero;
            for (var y = -radius; y < Height; y++)
            {
                if (y + radius < Height) sum += horizontal[(y + radius) * Width + x];
                if (y > radius) sum -= horizontal[(y - radius - 1) * Width + x];
                if (y >= 0) Pixels[y * Width + x] += sum * (scale * intensity);
            }
        }
    }

    /// <summary>Mirror the region above a horizon into the lower portion, with optional animated ripples.</summary>
    public void Reflect(int horizon, double seconds, float opacity = 0.5f, float ripple = 2)
    {
        if (horizon <= 0 || horizon >= Height) return;
        for (var y = horizon; y < Height && y < 2 * horizon; y++)
        {
            var offset = (int)Math.Round(Math.Sin(y * 0.85 + seconds * 2.5) * ripple);
            var strength = Math.Clamp(opacity * (Height - y) / (Height - horizon), 0, 1);
            for (var x = 0; x < Width; x++)
            {
                var source = Pixels[(2 * horizon - 1 - y) * Width + Math.Clamp(x + offset, 0, Width - 1)];
                Blend(x, y, source, strength);
            }
        }
    }
}
