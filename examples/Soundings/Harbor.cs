using System.Numerics;
using static System.MathF;

namespace Masrah.Examples;

internal sealed partial class Bay
{
    private const float WheelX = 149, WheelY = 89, WheelRadius = 10;
    private const int Glass = 0x6b8b9c, TowerGlass = 0x354971;
    private readonly record struct Window(int Pixel, int Reflection, int Circuit);
    private readonly List<Window> windows = [];

    // Single-bounce ray against the illustrated environment plane. Coordinates
    // are in the 320 x 180 composition, with +Z going away from the viewer.
    private static Vector2 Reflect(Vector2 origin, Vector3 incoming, Vector3 normal, float planeZ)
    {
        var ray = Vector3.Reflect(incoming, Vector3.Normalize(normal));
        return origin + new Vector2(ray.X, ray.Y) * (planeZ / ray.Z);
    }

    private void CacheWindows(bool night)
    {
        // Work from the finished plate so that nothing shines through a nearer
        // building. The glass normals and hit coordinates are fixed until resize.
        windows.Clear();
        var glass = Rgb.Hex(Glass).ToVector();
        var tower = Rgb.Hex(TowerGlass).ToVector();
        var warm = Rgb.Hex(night ? 0xffcb6e : 0xffb577).ToVector();
        for (var y = 51 * Height / 180; y < 97 * Height / 180; y++)
        for (var x = 0; x < 165 * Width / 320; x++)
        {
            var index = y * Width + x;
            var pixel = land.Pixels[index];
            if (pixel != glass && pixel != tower && pixel != warm) continue;
            var u = x * 320f / Width;
            var v = y * 180f / Height;
            if (u is >= 59 and <= 63 && pixel == warm) continue; // the Needle's elevator track
            var circuit = ((int)(u / 5) * 17 + (int)(v / 6) * 7) % 32;
            var hit = -1;
            if (pixel != warm)
            {
                var slope = pixel == tower ? -.32f : .21f + .06f * ((int)(u / 10) % 5);
                var point = Reflect(new(u, v), Vector3.UnitZ, new(slope, -.41f, -1), -50);
                var col = Math.Clamp((int)(point.X * Width / 320), 0, Width - 1);
                var row = Math.Clamp((int)(point.Y * Height / 180), 0, y - 1);
                hit = row * Width + col;
            }
            windows.Add(new(index, hit, circuit));
        }
    }

    private void Harbor(Sketch pen, int skip, float phase, bool night, bool rain, bool vectors = false)
    {
        var shift = skip * 180f / Height;
        if (shift >= Horizon) return;
        var frame = pen.Surface;
        var a = new Plate(pen, 0, -shift);
        var beacon = .5f + .5f * Cos(phase * 14);
        a.Glow(0xff3057, 61, 28, 3.6f, .12f + beacon * beacon * (night ? 1.05f : .68f));
        a.Glow(0xffedac, 61, 43, 8, night ? .18f : .09f);
        for (var x = 52; x < 72; x += 3)
            a.Glow(0xffc05b, x + 1, 47, 2.1f, .15f + .13f * Cos(x * .35f - phase * 5));
        var elevator = 71 + 18 * Cos(phase * 2);
        a.Bar(0xfff9cb, 60, elevator, 3, 3);
        a.Glow(0xffac5c, 61, elevator, 3, .5f);

        Span<float> brightness = stackalloc float[32];
        for (var i = 0; i < brightness.Length; i++)
        {
            var dim = Max(0, Sin(phase * (1 + i % 3) + i * 4.1f));
            brightness[i] = 1 - Round(24 * dim * dim * dim * dim) / 32;
        }
        var offset = skip * Width;
        foreach (var window in windows)
        {
            var index = window.Pixel - offset;
            if (index < 0) continue;
            ref var pane = ref frame.Pixels[index];
            var intensity = brightness[window.Circuit];
            if (window.Reflection < 0)
                pane *= night ? 1.15f * intensity : .6f + .4f * intensity;
            else
            {
                var reflection = window.Reflection >= offset ? frame.Pixels[window.Reflection - offset] : land.Pixels[window.Reflection];
                pane = Vector3.Lerp(pane, reflection, .62f) * (.72f + .46f * intensity);
            }
        }
        if (night)
        {
            a.Glow(0xffac54, 102, 57, 3.4f, .36f * brightness[3]);
            a.Glow(0xff7362, 130, 66, 2, .52f * brightness[15]);
        }

        // The frame and axle stand still. Each gondola hangs upright from a
        // moving spoke; the red and turquoise cars make rotation easy to follow.
        for (var i = 0; i < 12; i++)
        {
            var (s, c) = SinCos(phase + i * Tau / 12);
            var x = WheelX + WheelRadius * c;
            var y = WheelY + WheelRadius * s;
            var color = i switch { 0 => 0xff5949, 4 or 8 => 0x54fff2, _ => 0xffde89 };
            a.Line(i % 2 == 0 ? 0xc8f5ed : 0x6c829e, WheelX, WheelY, x, y, 1);
            a.Bar(color, x - 1.2f, y, 2.4f, 2);
            a.Glow(color, x, y + .7f, 2, night ? .65f : .23f);
        }
        a.Disc(0xfff7c5, WheelX, WheelY, 2);
        if (vectors) return;
        Lighthouse(frame, a, shift, phase, night, rain);
        Reflections(frame, a, skip, phase, night, elevator);
    }

    private void Lighthouse(PixelSurface frame, Plate a, float shift, float phase, bool night, bool rain)
    {
        const float lampX = 259.5f, lampY = 83;
        var sweep = phase * 3;
        var slope = -.055f + .19f * Sin(sweep);
        var reach = 90 + 14 * Cos(sweep);
        var power = (night ? .78f : .32f) + (rain ? .14f : 0);
        var color = Rgb.Hex(0xffedac).ToVector();
        var sy = Height / 180f;
        for (var x = (int)((lampX - reach) * Width / 320); x < 257 * Width / 320; x++)
        {
            var distance = lampX - (x + .5f) * 320 / Width;
            var axis = (lampY - shift + slope * distance) * sy;
            var radius = (1.4f + .125f * distance) * sy;
            var intensity = power * Max(0, 1 - distance / reach);
            var last = Math.Min(Height, (int)Ceiling(axis + radius));
            for (var y = Math.Max(0, (int)(axis - radius)); y < last; y++)
            {
                var d = Abs(y + .5f - axis) / radius;
                var softness = Math.Clamp(3 * (1 - d), 0, 1);
                frame.Blend(x, y, color, intensity * softness * (1 - .55f * d));
            }
        }
        a.Glow(0xffdf7d, lampX, lampY, 6, power * (.42f + .18f * Cos(sweep)));
        a.Glow(0xfff8cf, lampX, lampY, 2, .75f);
    }

    private void Reflections(PixelSurface frame, Plate a, int skip, float phase, bool night, float elevator)
    {
        var shore = (int)Round(Horizon * Height / 180f);
        var first = shore - skip;
        var last = Math.Min(Height, (int)Ceiling((waterline + 3) * Height / 180f));
        if (first <= 0 || last <= first) return;

        // The lower the camera, the more foreshortened the reflection. Trace a
        // row of parallel rays on each wave, sharing the vertical intersection.
        // Sample the lit scene before drawing boats, splashes and rain over it.
        const float slope = 1.08f;
        var cutoff = night ? new Vector3(.28f, .27f, .39f) : new Vector3(.56f, .45f, .42f);
        var extent = (180f - Horizon) / (last - first);
        for (var row = first; row < last; row++)
        {
            var depth = (row - first + .5f) * extent;
            var wave = (row - first) * 2.39f;
            var normal = new Vector3(.036f * Sin(wave), -1, .017f * Cos(wave * 3));
            var hit = Reflect(new(0, Horizon), new(0, slope, 1), normal, depth);
            var sourceY = Math.Clamp((int)(hit.Y * Height / 180), skip, shore - 1);
            var offset = (int)Round(hit.X * Width / 320);
            var intensity = (.62f + .28f * Sin(wave * 4)) * (night ? .86f : .50f);
            var drift = .5f + .5f * Sin(phase * 4 + wave);
            var pixels = frame.Row(row);
            var sky = frame.Row(sourceY - skip);
            // Short, broken facets rather than a perfect mirror. Keep the pattern
            // anchored in the water and vary its strength smoothly with time.
            for (var x = 0; x < Width;)
            {
                var hash = unchecked((uint)((x + 1) * 73856093 ^ (row - first) * 19349663));
                var length = Math.Min(Width - x, 1 + (int)(hash % 3) + (int)(depth * Width / 7400));
                var col = Math.Clamp(x + length / 2 + offset + (int)((hash >> 12) % 5) - 2, 0, Width - 1);
                var light = Vector3.Max(Vector3.Zero, sky[col] - cutoff);
                var index = sourceY * Width + col;
                if (night && index < skyMask!.Length && skyMask[index])
                {
                    // Only reflect the actual, unoccluded aurora. Its diffuse
                    // green and violet bands survive where point glints fall off.
                    light = .35f * light + 1.35f * Vector3.Max(Vector3.Zero, sky[col] - land.Pixels[index]);
                }
                var shimmer = (hash & 256) != 0 ? drift : 1 - drift;
                var reflectance = intensity * (.24f + .76f * ((hash >> 8) & 15) / 15) * (.72f + .28f * shimmer);
                var glow = light * reflectance;
                for (var i = x; i < x + length; i++) pixels[i] += glow;
                x += length;
            }
        }

        // The elevator is narrower than many facets. Project its moving lamp
        // explicitly as well, spreading its energy over a short train of ripples.
        var lampY = (int)Round((elevator + 1) * Height / 180) - skip;
        if (lampY < 0) return;
        var lamp = frame.Pixels[lampY * Width + 61 * Width / 320];
        var center = Horizon + (Horizon - elevator - 1) / slope / extent * 180 / Height;
        for (var i = -3; i <= 3; i++)
        {
            var ripple = Sin(i * 4.5f + phase * 5);
            var strength = (.7f + .25f * ripple) * (1 - Abs(i) / 4f);
            a.Ripple(lamp, 59 + 2 * ripple, center + 1.5f * i, 5 - Abs(i), strength);
        }
    }
}
