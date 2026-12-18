using System.Numerics;
using static System.MathF;

namespace Masrah.Examples;

internal sealed partial class Bay
{
    private bool[]? skyMask;

    private void Aurora(PixelSurface frame, int skip, float phase)
    {
        if (skyMask is null || skip * Width >= skyMask.Length) return;
        var dy = 180f / Height;
        var green = new Vector3(.04f, 1, .7f);
        var violet = new Vector3(.62f, .35f, .99f);
        for (var col = 0; col < Width; col++)
        {
            // Long traveling folds carry fine, faster ripples. The lower edge is
            // bright and sharply defined; the rays taper up into violet haze.
            var x = 320f * col / Width;
            var fold = x * .045f - phase * 2 + .8f * Sin(.018f * x + phase);
            var fringe = 37 + 10 * Sin(fold) + 5 * Cos(2.5f * fold + phase) + 2 * Sin(.16f * x - 4 * phase);
            var ray = .60f + .12f * Sin(.39f * x + phase * 5) + .09f * Cos(x * 1.76f - phase * 3);
            var strength = ray * (.86f + .14f * Sin(phase * 2 + x * .086f));
            var height = 31 + 10 * Cos(fold - phase);
            var end = Math.Min(skyMask.Length / Width, (int)((fringe + 6) / dy) + 1);
            for (var y = Math.Max(skip, (int)((fringe - height) / dy)); y < end; y++)
            {
                var i = y * Width + col;
                if (!skyMask[i]) continue;
                var d = fringe - y * dy;
                var fade = 1 - Abs(d) / (d < 0 ? 6 : height);
                var amount = (int)(Max(0, fade) * strength * 32) / 32f;
                var color = Vector3.Lerp(green, violet, Math.Clamp(d / height, 0, 1));
                frame.Pixels[i - skip * Width] = Vector3.Lerp(land.Pixels[i], color, amount);
            }
        }
    }

    // Independently phased sheets of drizzle and closer drops. Every impact has a
    // fixed location, so wind bends the streak but never drags the ring sideways.
    private void Rain(PixelSurface frame, double seconds, float phase, int skip, bool night)
    {
        var wind = .21f + .12f * Sin(phase * 3) + .075f * Sin(phase * 7);
        var tint = night ? new Vector3(.57f, .83f, 1) : new Vector3(.86f, .97f, 1);
        var sx = Width / 320f;
        var sy = Height / 180f;
        for (var i = 0; i < 165; i++)
        {
            var layer = i % 3;
            var clock = seconds / 20 * (18 + 7 * layer + i * 17 % 7) + i * .618034;
            var cycle = Math.Floor(clock);
            var progress = (float)(clock - cycle);
            var impact = 104 + i * 31 % 73;
            var y = impact * sy - skip;
            if (y < 0) continue;
            var x = ((i * 137 + (int)(cycle % 370 + 370) * 97) % 370 - 25) * sx;
            var alpha = .19f + .14f * layer;
            if (progress < .80f)
            {
                var remaining = (1 - progress / .80f) * (impact + 6);
                var gust = wind + .055f * Sin(x * .04f + phase * 5);
                var length = Math.Max(2, (int)((3 + 2 * layer) * sy));
                for (var j = 0; j < length; j++)
                {
                    var h = remaining + j / sy;
                    frame.Blend((int)Floor(x + h * gust * sx), (int)Floor(y - h * sy), tint, alpha * (1 - .72f * j / length));
                }
            }
            else
            {
                var age = (progress - .80f) * 5;
                var radius = 1 + (int)((2 + layer) * age * sx);
                var opacity = (1 - age) * .64f;
                for (var j = -radius; j <= radius; j++)
                {
                    var edge = Abs(j) == radius;
                    frame.Blend((int)x + j, (int)y, tint, edge ? opacity : opacity * .45f);
                    if (edge && age < .4f) frame.Blend((int)x + j, (int)y - 1, tint, opacity);
                }
            }
        }
    }
}
