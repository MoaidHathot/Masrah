using System.Numerics;

namespace Masrah.Playground;

public sealed class Plasma : Scene
{
    public override void Draw(Frame f)
    {
        var theme = f.Theme;
        f.ParallelShader(f.Bounds, pixel =>
        {
            var p = (pixel.UV - new Vector2(0.5f)) * pixel.Resolution / pixel.Resolution.Y;
            var t = pixel.Time * 0.32f;
            for (var i = 1; i <= 4; i++)
            {
                p.X += 0.35f / i * MathF.Sin(5 * p.Y * i + t * 1.2f);
                p.Y += 0.29f / i * MathF.Cos(4 * p.X * i - t);
            }
            var v = 0.5 + 0.5 * Math.Sin(9 * p.X + 4 * p.Y + t);
            var color = theme.Spectrum(p.X * 0.43 + p.Y * 0.35 - t * 0.12);
            return Rgb.Lerp(theme.Background, color, 0.11 + Math.Pow(v, 2) * 0.70)
                .Brighten(Math.Pow(v, 26) * 0.25);
        });
        var box = f.Bounds.Center(58, 9);
        f.Canvas.Box(box, theme.Primary, theme.Panel, BoxStyle.Double);
        PixelFont.Draw(f.Canvas, box.X + (box.Width - PixelFont.Measure("MASRAH")) / 2, box.Y + 2, "MASRAH", theme, f.Seconds);
        Widgets.Center(f.Canvas, box, box.Y + 7, "CHROMATIC TIDE     /     CPU PIXEL SHADER", theme.Muted);
    }
}
