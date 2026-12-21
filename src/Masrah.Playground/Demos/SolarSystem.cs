using System.Numerics;

namespace Masrah.Playground;

public sealed class SolarSystem : Scene
{
    public override void Draw(Frame f)
    {
        var art = f.Artwork(f.Bounds, Rgb.Hex(0x060a19));
        var p = art.Surface;
        var pen = new Sketch(p);
        var cx = p.Width * 0.5f;
        var cy = p.Height * 0.51f;
        var size = Math.Min(cx, cy * 1.65f) / 7.6f;
        var sun = Rgb.Hex(0xffba49).ToVector();
        int w = f.Bounds.Width * 2, h = f.Bounds.Height * 4;
        for (var i = 0; i < w; i++)
            p.Glow((i * 31 % w) * (float)p.Width / w, ((i * 117 + i * i) % h) * (float)p.Height / h,
                Vector3.One, 0.85f * art.Scale, 0.24f);
        p.Glow(cx, cy, sun, size * 1.3f, 0.52f);
        pen.Circle(cx, cy, size * 0.65f, sun * 1.6f);
        for (var i = 1; i <= 6; i++)
        {
            var radius = (i + 0.55f) * size;
            for (var a = 0f; a < MathF.Tau; a += 1 / Math.Max(1, radius))
                p.Blend((int)(cx + MathF.Cos(a) * radius), (int)(cy + MathF.Sin(a) * radius * 0.55f), f.Theme.Muted.ToVector(), 0.22f);
            var angle = (float)(i * 2.4 + f.Seconds * 1.6 / i);
            var x = cx + MathF.Cos(angle) * radius;
            var y = cy + MathF.Sin(angle) * radius * 0.55f;
            var ink = f.Theme.Spectrum(i * 0.17).ToVector();
            var r = size * (i == 5 ? 0.5f : 0.14f + 0.06f * (i % 4));
            pen.EllipseShaded(x, y, r, r, (u, v) => ink * (0.6f - 0.52f * (u * MathF.Cos(angle) + v * MathF.Sin(angle))));
            if (i == 5) pen.Ellipse(x, y, r * 1.6f, art.Scale, sun, 0.8f);
            else if (i >= 3) pen.Circle(x + MathF.Cos((float)f.Seconds + i) * r * 2, y + 1.5f * r, 1.5f * art.Scale, Vector3.One);
        }
        art.Present();
        f.Canvas.Text(2, 1, " ORBITAL ATLAS  /  VECTOR SKETCH ", f.Theme.Primary, CellStyle.Bold, background: f.Theme.Background);
        f.RequestNextFrame();
    }
}
