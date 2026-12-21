using System.Numerics;

namespace Masrah.Playground;

// The engine supplies color + depth storage; the intersection and shading are all user code.
public sealed class Raytracing : Scene
{
    private readonly record struct Sphere(Vector3 Center, float Radius, Vector3 Tint);

    public override void Draw(Frame f)
    {
        var art = f.Artwork(f.Bounds);
        var p = art.Surface;
        var depth = p.Depth;
        var sky = f.Theme.Secondary.ToVector() * .48f;
        var horizon = f.Theme.Background.ToVector();
        var t = (float)f.Seconds;
        Span<Sphere> balls =
        [
            new(new(-0.98f, -0.16f, 1.5f + MathF.Sin(t)), 0.84f, f.Theme.Primary.ToVector()),
            new(new(0.8f, -0.38f, 1.7f - MathF.Sin(t)), 0.62f, f.Theme.Secondary.ToVector()),
            new(new(0, 0.54f + 0.2f * MathF.Cos(2 * t), 1.1f), 0.43f, f.Theme.Accent.ToVector())
        ];
        var light = Vector3.Normalize(new Vector3(MathF.Sin(t), 1, -0.7f));
        for (var y = 0; y < p.Height; y++)
        for (var x = 0; x < p.Width; x++)
        {
            var uv = new Vector3(x - p.Width * 0.5f, p.Height * 0.5f - y, p.Height * 1.23f);
            var direction = Vector3.Normalize(uv);
            var origin = new Vector3(0, 0.35f, -3);
            var attenuation = Vector3.One;
            var pixel = Vector3.Zero;
            for (var bounce = 0; bounce < 3; bounce++)
            {
                var nearest = direction.Y < 0 ? (-1 - origin.Y) / direction.Y : float.PositiveInfinity;
                var hit = -1;
                for (var i = 0; i < balls.Length; i++)
                {
                    var v = balls[i].Center - origin;
                    var b = Vector3.Dot(v, direction);
                    var disc = b * b - v.LengthSquared() + balls[i].Radius * balls[i].Radius;
                    if (disc <= 0) continue;
                    var d = b - MathF.Sqrt(disc);
                    if (d <= 0.001f || d >= nearest) continue;
                    hit = i;
                    nearest = d;
                }
                if (bounce == 0) depth[y * p.Width + x] = nearest;
                if (nearest > 50)
                {
                    pixel += attenuation * Vector3.Lerp(sky, horizon, Math.Clamp(direction.Y * 2, 0, 1));
                    break;
                }
                origin += direction * nearest;
                var n = hit < 0 ? Vector3.UnitY : Vector3.Normalize(origin - balls[hit].Center);
                var floor = ((int)MathF.Floor(origin.X) + (int)MathF.Floor(origin.Z)) % 2 == 0 ? 0.16f : 0.05f;
                var ink = hit < 0 ? new Vector3(floor, floor, floor * 1.4f) : balls[hit].Tint;
                direction = Vector3.Reflect(direction, n);
                var shine = MathF.Pow(Math.Max(0, Vector3.Dot(direction, light)), 45);
                pixel += attenuation * (ink * (0.16f + Math.Max(0, Vector3.Dot(n, light)) * 0.78f) + new Vector3(shine));
                attenuation *= 0.44f;
                origin += n * 0.002f;
            }
            p.Pixels[y * p.Width + x] = pixel;
        }
        art.Present();
        f.Canvas.Text(2, 1, " GLASSHOUSE  /  3 BOUNCES ", f.Theme.Primary, CellStyle.Bold, background: f.Theme.Background);
        f.RequestNextFrame();
    }
}
