using System.Numerics;
using static System.MathF;

namespace Masrah.Examples;

internal sealed partial class AcreArt
{
    // Looking down +Z. Rays above the spring line hit a cylindrical vault; below
    // it they hit the cut rock, the boardwalk or the water alongside it. Translation
    // along Z leaves the intersections invariant, so cache them once per viewport.
    private sealed class Vault
    {
        private const float FloorY = .64f, Period = 2.25f, Far = 9, Horizon = 96;
        private readonly record struct Sample(float X, float Y, float Z, float Course, float Haze);
        private readonly Sample[] hits;
        private readonly int width, height;
        private readonly Func<Pixel, Rgb> material;
        private float phase, travel, light, daylight;
        private Vector2 torch;

        public Vault(int width, int height)
        {
            this.width = width;
            this.height = height;
            material = Shade;
            hits = new Sample[width * height];
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var u = ((x + .5f) * 320 / width - 160) / 90;
                    var v = ((y + .5f) * 180 / height - Horizon) / 90;
                    var wall = v < 0 ? 1 / Sqrt(u * u + v * v) : 1 / Max(.0001f, Abs(u));
                    var floor = v > 0 ? FloorY / v : float.PositiveInfinity;
                    var d = Min(floor, wall);
                    var course = floor < wall ? -1 : (v < 0 ? Atan2(Abs(u), -v) : PI / 2 + v * d) * 5;
                    hits[y * width + x] = new(u * d, v * d, d, course, Math.Clamp((d - 1.7f) / (Far - 1.7f), 0, 1));
                }
        }

        public void Draw(Sketch pen, float angle, float darkness, bool lamps, bool serial, Vector2 pointer)
        {
            phase = angle;
            travel = phase / Tau * Period * 6;
            // Flicker is local to the lantern sprites. Keep indirect illumination
            // steady so a flame doesn't change every distant stone every frame.
            light = lamps ? .93f : 0;
            daylight = 1 - .52f * darkness;
            torch = pointer;
            // All inputs above are read-only for the duration of the shader pass.
            if (serial) pen.Surface.Shader(material);
            else pen.Surface.ParallelShader(material);
            Details(pen, phase, travel, daylight, lamps);
        }

        internal static void Details(Sketch pen, float phase, float travel, float daylight, bool lamps)
        {
            var art = new Plate(pen);
            art.Glow(0x47dce9, 160, Horizon, 22, .22f * daylight);
            for (var side = -1; side <= 1; side += 2)
            {
                // Perspective-projected handrail and posts, farthest first.
                art.Line(0x17162a, 160 + side * 5, Horizon + 3, 160 + side * 126, Horizon + 71, 3);
                art.Line(0xf8a761, 160 + side * 5, Horizon + 2, 160 + side * 126, Horizon + 70, 1);
                for (var i = 13; i >= 0; i--)
                {
                    var d = i * Period * .5f + .8f - travel % Period;
                    if (d < .36f || d > Far) continue;
                    var x = 160 + side * 45 / d;
                    art.Line(0x332038, x, Horizon + 24 / d, x, Horizon + 60 / d, 2.7f / d);
                    art.Disc(0xf7a653, x, Horizon + 24 / d, 1.8f / d);
                    if (i % 2 != 0 || d < .42f) continue;
                    var lampX = 160 + side * 75 / d;
                    var lampY = Horizon - 10 / d;
                    art.Line(0x2a1c29, lampX, Horizon - 51 / d, lampX, lampY, 1.2f / d);
                    Lamp(new Plate(pen, lampX, lampY, .89f / d, .045f * Sin(phase * 6 + i)), phase + i, lamps, .89f / d);
                }
            }
            if (lamps)
                for (var i = 0; i < 56; i++)
                {
                    var z = .4f + (i * .731f + 24 - travel) % 8;
                    var x = 160 + (i * 53 % 170 - 85 + 4 * Sin(phase * 5 + i)) / z;
                    var y = Horizon + (i * 71 % 118 - 78 + 4 * Sin(phase * 4 + i)) / z;
                    art.Glow(0xffc257, x, y, 1.9f / z, .52f * (1 + Sin(i + phase * 6)));
                }
        }

        private static float Grain(int x, int y)
        {
            var h = unchecked((uint)(x * 265443577 ^ y * 19349663));
            h = unchecked((h ^ (h >> 15)) * 0x85ebca6bu);
            return (h >> 24) / 255f;
        }

        private Rgb Shade(Pixel pixel)
        {
            ref readonly var hit = ref hits[(int)(pixel.UV.Y * height) * width + (int)(pixel.UV.X * width)];
            if (hit.Z >= Far)
                return hit.Y > .2f ? Rgb.Hex(0x1ba4b1) : Rgb.Lerp(Rgb.Hex(0x4fc9dd), Rgb.Hex(0xffefae), daylight);
            var x = Abs(hit.X);
            var z = hit.Z + travel;
            var segment = z % Period;
            var along = segment - .8f;
            if (along > Period * .5f) along -= Period;
            var d = pixel.UV - torch;
            d.X *= 1.75f;
            var spot = light * Max(0, 1 - 15 * d.LengthSquared());
            var fire = Round(24 * light / (1 + 5 * along * along + 2 * (hit.Y + .11f) * (hit.Y + .11f) + 2 * (1 - x) * (1 - x))) / 24;
            Vector3 color;
            if (hit.Course < 0)
            {
                if (x < .515f)
                {
                    var board = z * (10 / Period);
                    var seam = board - Floor(board);
                    var wood = .55f + .4f * Grain((int)board % 60, 9);
                    if (seam < .08f && hit.Z < 4) wood *= .36f;
                    if (x > .47f) wood *= 1.4f;
                    color = new Vector3(.23f, .14f, .19f) * wood + new Vector3(.92f, .47f, .13f) * (fire + spot) * wood;
                }
                else
                {
                    var wave = Sin(hit.Z * 38 + phase * 8 + 5 * Sin(28 * hit.X + phase * 4));
                    var reflection = Max(0, 1 - Abs(x - .83f + .04f * wave) * 7);
                    color = new Vector3(.02f, .36f, .44f) * (.63f + .25f * wave) +
                        new Vector3(1, .65f, .15f) * ((1 + wave) * fire * reflection + spot * .46f);
                }
            }
            else
            {
                var course = (int)hit.Course;
                var blocks = z * (4 / Period) + (course & 1) * .5f;
                var mortar = Min(hit.Course - course, blocks - Floor(blocks));
                var grain = Grain(course, (int)blocks % 24);
                var stone = .55f + .46f * grain;
                // Grain moves with the blocks; fade the finest detail in the distance.
                if (hit.Z < 3.5f)
                    stone += (Grain((int)(hit.Course * 7), (int)(z * 8) % 108) - .5f) * .12f * (1 - hit.Z / 3.5f);
                if (hit.Z < 4 && mortar < .056f) stone *= .38f;
                if (segment < .20f) stone *= segment < .052f ? 1.25f : .50f;
                color = (new Vector3(.11f, .095f, .19f) + new Vector3(1.55f, .65f, .155f) * (fire + spot)) * stone;
                if (hit.Y > .33f) color += new Vector3(0, .17f, .21f) * ((hit.Y - .33f) * 3);
            }
            return Rgb.FromVector(Vector3.Lerp(color, new Vector3(.08f, .50f, .64f) * daylight, hit.Haze));
        }
    }
}
