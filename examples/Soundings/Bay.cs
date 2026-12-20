using System.Numerics;
using static System.MathF;

namespace Masrah.Examples;

internal sealed partial class Bay
{
    private readonly PixelSurface land, light;
    private readonly Rgb[] depths = new Rgb[97];
    private readonly Func<Pixel, Rgb> illuminate;
    private readonly int[] swell;
    private readonly bool[] foreground;
    private int farSkip;
    private Sketch? pen;
    private bool? dark;
    private float waterline;
    private float fold, interference, rake;
    public int Width => land.Width;
    public int Height => land.Height;

    public Bay(int columns, int rows)
    {
        land = new(columns, rows);
        light = new(columns, rows);
        swell = new int[Width];
        foreground = new bool[Width * (Height * 72 / 180)];
        illuminate = Light;
    }

    public void Draw(PixelSurface p, float depth, double seconds, bool night, bool rain, bool serial, Vector2 ping, float age)
    {
        if (dark != night)
        {
            PaintSeattle(night);
            var black = Rgb.Hex(night ? 0x080f2d : 0x051b37);
            var blue = Rgb.Hex(night ? 0x164887 : 0x046280);
            var teal = Rgb.Hex(night ? 0x1994b5 : 0x1ab7ad);
            var mint = Rgb.Hex(night ? 0x6affea : 0xc4ffd9);
            for (var i = 0; i < depths.Length; i++)
                depths[i] = i < 32 ? Rgb.Lerp(black, blue, i / 32d) : i < 64
                    ? Rgb.Lerp(blue, teal, (i - 32) / 32d) : Rgb.Lerp(teal, mint, (i - 64) / 32d);
            dark = night;
        }
        if (pen?.Surface != p) pen = new Sketch(p);
        var phase = (float)((seconds % 20 + 20) % 20 * Tau / 20);
        var cut = 198 - 104 * depth;
        waterline = cut;
        Animal = Calf = Plane = DistantPlane = Boat = Mountain = Tower = Breach = default;
        var shift = 22 * Math.Clamp((depth - .22f) / .78f, 0, 1) + Max(0, depth - 1) * 104;
        var skip = (int)Round(shift * Height / 180);
        if (cut > -4)
        {
            land.Pixels.AsSpan(skip * Width).CopyTo(p.Pixels);
            if (night) Aurora(p, skip, phase);
            FarFlight(pen, seconds, phase, skip);
            Harbor(pen, skip, phase, night, rain);
            Sky(pen, phase, skip * 180f / Height, seconds, night);
            if (rain) Rain(p, seconds, phase, skip, night);
        }
        if (cut < 184)
        {
            // Only this optical pass runs on workers; all other drawing is ordered.
            // The phase offsets are uniform across millions of native samples.
            (rake, var cosine) = SinCos(phase);
            fold = .21f * rake;
            interference = .35f * cosine;
            if (serial) light.Shader(illuminate, phase);
            else light.ParallelShader(illuminate, phase);
            Submerge(p, cut, phase, night);
            Pod(pen, phase, cut, night);
        }
        if (age is >= 0 and < 2.5f) Pulse(p, ping, age);
    }

    // Refracted bands converge toward the surface. A small palette keeps slight
    // movement in a light shaft from invalidating the entire underwater backdrop.
    private Rgb Light(Pixel pixel)
    {
        var y = pixel.UV.Y * 180 - waterline;
        if (y < -4) return default;
        var z = Math.Clamp(y / (186 - waterline), 0, 1);
        var x = pixel.UV.X;
        var u = (x + y * .00175f) / (1 + z * .23f);
        var t = pixel.Time;
        var band = Sin(35 * u + fold) + .48f * Sin(69 * u + interference);
        var beam = Max(0, band) * .16f + (band > .78f ? .10f : 0) + Max(0, Sin(130 * u + rake) - .65f) * .30f;
        var caustic = y < 15 ? .14f * Sin(y * 1.9f + Sin(29 * x + t * 4) * 2 + 3 * t) * (1 - y / 15) : 0;
        var level = .18f + (.52f + beam) * (1 - z) - (x - .5f) * (x - .5f) * .68f + caustic;
        return depths[Math.Clamp((int)(level * 96), 0, 96)];
    }

    private void Submerge(PixelSurface p, float cut, float phase, bool night)
    {
        var top = Math.Clamp((int)Floor((cut - 4) * Height / 180), 0, Height);
        var bottom = Math.Clamp((int)Ceiling((cut + 4) * Height / 180), 0, Height);
        light.Pixels.AsSpan(bottom * Width).CopyTo(p.Pixels.AsSpan(bottom * Width));
        if (top >= bottom) return;
        var rim = Rgb.Hex(night ? 0x93ffe3 : 0xffefba).ToVector();
        for (var x = 0; x < Width; x++)
        {
            var u = x * 320f / Width;
            var wave = 1.7f * Sin(u * .069f + phase * 4) + .83f * Sin(u * .18f - phase * 8) + .43f * Cos(u * .34f + phase * 7);
            swell[x] = (int)Round((cut + wave) * Height / 180);
        }
        for (var y = top; y < bottom; y++)
        {
            var row = p.Row(y);
            var water = light.Row(y);
            for (var x = 0; x < row.Length; x++)
            {
                var d = y - swell[x];
                if (d >= 0) row[x] = d == 0 ? rim : d == 1 ? water[x] * .43f : water[x];
            }
        }
    }

    private static void Pulse(PixelSurface p, Vector2 origin, float age)
    {
        for (var i = 0; i < 3; i++)
        {
            var u = (age - i * .23f) / 2;
            if (u is < 0 or > 1) continue;
            var r = Sqrt(u) * 130;
            int steps = Math.Max(480, (int)Ceiling(Tau * r * Max(p.Width / 320f, p.Height / 180f)));
            for (var k = 0; k < steps; k++)
            {
                var (s, c) = SinCos(k * Tau / steps);
                p.Add((int)((origin.X + r * c) * p.Width / 320), (int)((origin.Y + r * s) * p.Height / 180),
                    new Vector3(.15f, .9f, .7f) * (1 - u));
            }
        }
    }

    // Each vessel has its own clock. Jitter the time of each offscreen crossing,
    // not the position each frame: constant velocity on screen, repeatable on seek.
    private static float Crossing(double seconds, double period, double offset, int seed)
    {
        double Arrival(int n) => n is 0 or 1 ? n : n + .09 * Math.Sin(n * 71.37 + seed);
        var t = seconds / period + offset;
        var leg = (int)Math.Floor(t);
        if (t < Arrival(leg)) leg--;
        else if (t >= Arrival(leg + 1)) leg++;
        var start = Arrival(leg);
        return (float)((t - start) / (Arrival(leg + 1) - start));
    }

    private static float FerryX(double seconds) => -48 + 416 * Crossing(seconds, 41, .371, 17);

    // The trailing birds are all to the right of the lead. Reset the formation
    // only once the last wingtip has left the left edge of the 320-unit view.
    private static readonly (float Trail, float Height, float Size)[] Flock =
    [
        (0, 0, 1), (11, 5, .92f), (15, -4, .78f),
        (24, 9, 1.04f), (29, -8, .84f), (40, 12, .76f)
    ];

    private static void Gulls(Sketch sketch, double seconds, float phase, float shift, bool night)
    {
        var lead = 342 - 416 * Crossing(seconds, 24, .18, 53);
        var altitude = 39 - shift + 2.8f * Sin(phase * 2);
        var ink = night ? 0x101f3c : 0x193553;
        for (var i = 0; i < Flock.Length; i++)
        {
            var (trail, height, size) = Flock[i];
            var x = lead + trail;
            if (x is < -7 or > 327) continue;
            var y = altitude + height + 1.1f * Sin(phase * 3 + i * 1.7f);
            if (y < -6) continue;
            // Occasionally coast with outstretched wings. Each gull has its own
            // wingbeat and glide phase, independent of its forward velocity.
            var glide = .5f + .5f * Cos(phase * 5 + i * 2.3f);
            var beat = (1 - glide * glide) * Sin(phase * (41 + i * 2) + i * 1.8f);
            var tip = -1.2f + 2.9f * beat;
            var elbow = -1.6f + 1.2f * beat;
            var gull = new Plate(sketch, x, y, size, .11f * Sin(phase * 3 + i));
            gull.Fill(ink, new(-5.6f, tip), new(-2.6f, elbow), new(0, -.55f),
                new(2.6f, elbow), new(5.6f, tip), new(2.5f, elbow + 1.15f),
                new(.35f, .9f), new(-.5f, .9f), new(-2.6f, elbow + 1.15f));
        }
    }

    private void Sky(Sketch sketch, float phase, float shift, double seconds, bool night)
    {
        Mountain = new(226, 69 - shift, 42, 24);
        Tower = new(61, 63 - shift, 12, 35);
        var ferryX = FerryX(seconds);
        Boat = new(ferryX, 104 - shift, 27, 7);
        Ferry(new Plate(sketch, ferryX, 110 - shift + .6f * Sin(phase * 8)), night);
        Gulls(sketch, seconds, phase, shift, night);
        var range = Math.Clamp(shift / 22, 0, 1);
        // A wider route leaves a pause between passes. This plane climbs away
        // from the viewer, gradually getting smaller and slower in projection.
        var leg = Crossing(seconds, 15, .41, 83);
        var px = -130 + 600 * leg / (.86f + .14f * leg);
        var py = 26 - range * 8 + 3 * Sin(phase * 3) - Max(0, shift - 22);
        var scale = (1.07f - .27f * range) * (1.18f - .42f * leg);
        Plane = new(px, py, 36 * scale, 17 * scale);
        if (px is > -50 and < 370)
            Floatplane(new Plate(sketch, px, py, scale, -.04f + .06f * Sin(phase * 2)), phase);
        // Use the camera position, not its pixel-rounded skyline offset. Otherwise
        // switching resolution at the waterline can introduce a second adult.
        if (waterline > 94) Jump(sketch, seconds, phase, shift, night);
    }

    private static void Ferry(Plate a, bool night)
    {
        const int green = 0x076360, hull = 0x0b233a, white = 0xfff1cc;
        var wake = Rgb.Hex(0xccf4df).ToVector();
        a.Ripple(wake, -43, 1, 69, .38f);
        a.Ripple(wake, -32, 3, 15, .6f);
        a.Fill(hull, new(-26,-5), new(27,-5), new(23,0), new(-23,0));
        a.Bar(green, -24, -6, 48, 3);
        a.Bar(white, -21, -11, 42, 6);
        a.Bar(green, -22, -12, 44, 1.5f);
        for (var i = -20; i < 20; i += 4) a.Bar(night ? 0xffac58 : hull, i, -10, 2, 2);
        a.Bar(hull, -3, -17, 4, 5);
        for (var i = -15; i <= 15; i += 30)
        {
            a.Bar(white, i - 4, -15, 8, 3);
            a.Bar(green, i - 3, -15, 6, 2);
            a.Bar(hull, i, -19, 1, 4);
        }
        if (a.Fine)
        {
            // Wheelhouse glazing, railings, life rings and a fine bow wave.
            a.Line(white, -23, -12.9f, 23, -12.9f, .45f);
            for (int x = -22; x <= 22; x += 2) a.Line(white, x, -13, x, -11.5f, .32f);
            for (int end = -15; end <= 15; end += 30)
            {
                for (int i = -2; i <= 2; i += 2) a.Bar(night ? 0xffc560 : 0x21556c, end + i - .7f, -14.5f, 1.4f, 1.3f);
                a.Disc(0xf34b21, end, -6.2f, 1.05f);
                a.Disc(white, end, -6.2f, .49f);
            }
            a.Line(0x2ca195, -23, -2, 24, -2, .48f);
            a.Ripple(wake, 16, .3f, 11, .85f);
            a.Ripple(wake, -42, 2.2f, 26, .65f);
        }
    }

    private void FarFlight(Sketch sketch, double seconds, float phase, int skip)
    {
        // The slower return flight stays in front of Rainier but passes behind
        // downtown. Haze reduces contrast and a blue tail distinguishes it.
        var leg = Crossing(seconds, 28.6, .086, 31);
        var x = 395 - 489 * leg;
        if (x is < -23 or > 343) return;
        var y = 42 + 4 * Sin(phase * 2) - skip * 180f / Height;
        var size = .39f + .14f * leg;
        farSkip = skip;
        DistantPlane = new(x, y, 36 * size, 17 * size);
        Floatplane(new Plate(sketch, x, y, size, .04f * Cos(phase * 2), mirror: true), phase, distant: true);
        var start = Math.Max(0, (int)((x - 24) * Width / 320));
        var end = Math.Min(Width, (int)Ceiling((x + 24) * Width / 320));
        var top = Math.Max(0, (int)((y - 12) * Height / 180));
        var bottom = Math.Min(foreground.Length / Width - skip, (int)Ceiling((y + 12) * Height / 180));
        for (var row = top; row < bottom; row++)
        for (var col = start; col < end; col++)
        {
            var i = row * Width + col;
            var world = i + skip * Width;
            if (foreground[world]) sketch.Surface.Pixels[i] = land.Pixels[world];
        }
    }

    private static void Floatplane(Plate a, float phase, bool distant = false)
    {
        var black = distant ? 0x374969 : 0x162740;
        var cream = distant ? 0xcde1e2 : 0xfff6cf;
        var red = distant ? 0x235583 : 0xc44021;
        var orange = distant ? 0x4494b3 : 0xfe7c20;
        var yellow = distant ? 0xe8eeee : 0xffbd34;
        // Paired floats, struts and high wing give the little bush plane its silhouette.
        a.Line(black, -11, 1, -7, 12, 2);
        a.Line(black, 12, 1, 16, 12, 2);
        a.Line(black, 12, 3, -7, 12);
        a.Fill(black, new(-20,10), new(18,10), new(24,8), new(21,13), new(-10,14));
        a.Fill(cream, new(-21,10), new(20,10), new(24,8), new(21,11), new(-12,12));
        a.Fill(black, new(-13,13), new(21,13), new(27,11), new(24,15), new(-6,16));
        a.Fill(yellow, new(-13,13), new(23,13), new(27,11), new(23,14), new(-7,15));
        a.Fill(red, new(-30,0), new(-34,-14), new(-28,-14), new(-19,-3), new(-5,-5), new(4,-8),
            new(14,-7), new(20,-3), new(27,-2), new(27,4), new(18,7), new(-4,5));
        a.Fill(orange, new(-31,-4), new(-7,-5), new(5,-9), new(13,-7), new(20,-2), new(26,-2), new(26,3), new(-7,2));
        a.Fill(cream, new(-30,-4), new(-5,-2), new(24,1), new(22,3), new(-16,0));
        a.Fill(black, new(-6,-5), new(3,-9), new(14,-8), new(20,-2), new(-5,-2));
        a.Fill(0x86d3d7, new(12,-7), new(14,-7), new(18,-3), new(13,-3));
        a.Line(yellow, 2,-8, 2,-2, 2);
        a.Line(yellow, 10,-8, 11,-2, 2);
        a.Line(black, 7,4, -10,-10);
        a.Line(black, 8,4, 10,-9);
        a.Fill(black, new(-18,-11), new(21,-11), new(16,-8), new(-10,-8));
        a.Fill(yellow, new(-19,-13), new(23,-12), new(21,-10), new(-14,-10));
        a.Fill(yellow, new(-38,-5), new(-22,-5), new(-19,-3), new(-36,-3));
        a.Line(cream, -32,-10, -28,-10, 2);
        a.Line(black, 26,-2, 26,4, 3);
        var prop = 8 * Cos(phase * 73);
        a.Line(black, 27,1 - prop, 30,1 + prop, 1.4f);
        a.Disc(cream, 28,1, 2);
        if (a.Fine && !distant)
        {
            // Cockpit glare, fuselage seams and twin float steps.
            a.Line(cream, 12.4f, -6.5f, 14.2f, -3.6f, .55f);
            a.Line(0x608fa5, -.8f, -6, 2.1f, -4, .62f);
            a.Line(red, 10.8f, -.6f, 10.8f, 5, .45f);
            a.Bar(black, 8, .6f, 1.6f, .55f);
            a.Line(red, -14, -11, 18, -11, .55f);
            a.Line(cream, 2, 14, 12, 14, .55f);
            a.Line(black, 5, 10.4f, 6, 11.8f, .6f);
            a.Line(black, 10, 13.3f, 11, 14.7f, .6f);
        }
        if (distant)
        {
            a.Glow(0xff5037, -31, -12, 4, .6f + .35f * Cos(phase * 16));
            a.Glow(0xffe6ad, 25, 2, 3, .75f);
        }
    }
}
