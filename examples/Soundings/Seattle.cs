using System.Numerics;

namespace Masrah.Examples;

internal sealed partial class Bay
{
    private const int Horizon = 101;
    partial void BeginSkyline();

    // The skyline, mountain, headlands and their broken reflections are one cached plate.
    private void PaintSeattle(bool night)
    {
        var art = new Plate(new Sketch(land));
        var random = new Random(206);
        var top = Rgb.Hex(night ? 0x101436 : 0x518aa6);
        var middle = Rgb.Hex(night ? 0x325189 : 0xffad82);
        var bottom = Rgb.Hex(night ? 0xb27fa8 : 0xffdc8a);
        for (var y = 0; y < Height; y++)
        {
            var v = 180f * y / Height / Horizon;
            var tint = v < .64f ? Rgb.Lerp(top, middle, v / .64f) : Rgb.Lerp(middle, bottom, (v - .64f) / .36f);
            land.Row(y).Fill(tint.ToVector());
        }
        var sky = night ? 0x7e86ae : 0xffd6aa;
        var sun = night ? 0xc3fffc : 0xfff1b8;
        land.Glow(Width * .575f, Height * .34f, Rgb.Hex(sun).ToVector(), Height * .19f, .22f);
        if (night)
        {
            // Borrow the submerged light buffer while painting the static plate.
            // Preserve only open sky in the mask, including gaps in the Needle.
            skyMask ??= new bool[foreground.Length];
            land.Pixels.AsSpan(0, skyMask.Length).CopyTo(light.Pixels);
            var stars = new Random(47);
            for (var i = 0; i < 120; i++) art.Bar(0xc7f9ff, stars.Next(320), stars.Next(72), 1);
        }
        art.Disc(sun, 184, 61, night ? 13 : 25);
        if (night)
        {
            art.Disc(0x92d9e3, 178, 60, 3.5f);
            art.Disc(0x92d9e3, 185, 54, 2);
            art.Disc(0x92d9e3, 185, 66, 1.8f);
        }
        else
        {
            art.Bar(0xffd494, 154, 67, 53, 1.4f);
            art.Bar(0xffd494, 158, 72, 35, 2);
        }
        // Long tapered cloud banks, lit from underneath.
        for (var i = 0; i < 13; i++)
        {
            float x = random.Next(-25, 320), y = random.Next(14, 77), w = random.Next(23, 67);
            art.Fill(night ? 0x444e82 : 0xe89889, new(x, y), new(x + w * .33f, y - 2), new(x + w * .46f, y - 1),
                new(x + w * .65f, y - 4), new(x + w * .79f, y - 3), new(x + w, y + 1));
            art.Bar(sky, x + 6, y + 1, w * .73f);
        }

        Rainier(art, night);
        for (var k = 0; k < 3; k++)
        for (var x = 0; x < 320; x++)
        {
            var wave = 5 * MathF.Sin(x * .043f + k * 2) + 2 * MathF.Cos(x * .093f - k * 3);
            var y = (int)(80 + 8 * k + wave + random.Next(-1, 2));
            var ink = k switch { 0 => night ? 0x364773 : 0x986688, 1 => night ? 0x233763 : 0x55547a, _ => night ? 0x152450 : 0x2c4869 };
            art.Bar(ink, x, y, 1.25f, Horizon - y);
        }
        // Separate open sky, distant scenery and foreground silhouettes. The
        // far floatplane can cross a cloud or the mountain but not the Needle.
        if (night)
            for (var i = 0; i < skyMask!.Length; i++) skyMask[i] = land.Pixels[i] == light.Pixels[i];
        land.Pixels.AsSpan(0, foreground.Length).CopyTo(light.Pixels);
        BeginSkyline();
        Skyline(art, night);
        CacheWindows(night);
        var forest = night ? 0x0b1b37 : 0x113446;
        art.Fill(forest, new(239,101), new(251,96), new(271,94), new(285,88), new(320,76), new(320,102));
        for (var x = 262; x < 325; x += random.Next(2, 5))
        {
            float y = 99 - (x - 261) * .33f, h = random.Next(6, 14) + (x - 259) * .19f;
            for (var i = 0; i < 3; i++)
            {
                var r = h * (.09f + .05f * i);
                var tip = y - h + i * h * .26f;
                art.Fill(forest, new(x - r, tip + .53f * h), new(x, tip), new(x + r, tip + .53f * h));
            }
        }
        // A little harbor light against the dark firs.
        art.Fill(0xffe5b0, new(256,95), new(258,84), new(261,84), new(263,95));
        art.Bar(0xde5340, 257, 88, 5, 3);
        art.Bar(0x141f3b, 256, 82, 7, 3);
        art.Bar(0xfff0aa, 258, 82, 3, 2);
        art.Fill(0xba4736, new(255,82), new(259,78), new(264,82));

        for (var i = 0; i < foreground.Length; i++)
        {
            foreground[i] = land.Pixels[i] != light.Pixels[i];
            if (night && foreground[i]) skyMask![i] = false;
        }

        var shore = (int)Math.Round(Height * Horizon / 180d);
        var ocean = Rgb.Hex(night ? 0x081939 : 0x03394a);
        for (var y = shore; y < Height; y++)
        {
            var depth = (float)(y - shore) / (Height - shore);
            var baseColor = Rgb.Lerp(Rgb.Hex(night ? 0x335b89 : 0x38a5ab), ocean, Math.Sqrt(depth)).ToVector();
            var row = land.Row(y);
            for (var x = 0; x < row.Length;)
            {
                var count = Math.Min(row.Length - x, random.Next(2, 6) + (int)(depth * 8));
                var rx = Math.Clamp(x + random.Next(-5, 6), 0, Width - 1);
                var ry = Math.Max(0, shore - 1 - random.Next(0, 4) - (int)((y - shore) * .72f));
                var reflected = Vector3.Lerp(baseColor, land.Pixels[ry * Width + rx], .65f * (1 - depth));
                var color = reflected * (.89f + random.NextSingle() * .22f);
                if (Math.Abs(320f * x / Width - 184) < random.Next(2, 18) + 14 * depth && random.Next(3) != 0)
                    color = Vector3.Lerp(color, Rgb.Hex(night ? 0x64eddc : 0xffb76c).ToVector(), .79f - .56f * depth);
                row.Slice(x, count).Fill(color);
                x += count;
            }
        }
    }

    private static void Rainier(Plate a, bool night)
    {
        var rock = night ? 0x334475 : 0x796092;
        var glacier = night ? 0x6494c0 : 0xf18d83;
        var snow = night ? 0xb1e9ea : 0xffedd0;
        var shade = night ? 0x4b6395 : 0xb27595;
        a.Fill(rock, new(99,96), new(134,83), new(154,75), new(169,74), new(185,65), new(193,62), new(202,51),
            new(209,48), new(214,43), new(225,43), new(230,46), new(237,46), new(244,54), new(257,59),
            new(264,67), new(275,71), new(290,79), new(315,90), new(320,100), new(99,100));
        a.Fill(shade, new(220,45), new(231,46), new(237,46), new(244,54), new(257,59), new(264,67), new(278,74),
            new(252,68), new(240,58), new(249,70), new(237,64), new(235,75), new(228,58), new(229,66));
        a.Fill(glacier, new(143,82), new(181,68), new(194,61), new(202,51), new(209,48), new(214,43), new(225,43),
            new(224,55), new(233,76), new(218,57), new(217,69), new(211,64), new(202,75), new(206,60),
            new(189,76), new(195,65), new(174,80), new(171,77));
        a.Fill(snow, new(165,77), new(185,65), new(193,62), new(202,51), new(209,48), new(214,43), new(225,43),
            new(230,46), new(237,46), new(244,54), new(257,59), new(268,70), new(247,59), new(253,65),
            new(236,52), new(242,63), new(227,49), new(231,58), new(222,48), new(217,53), new(223,64),
            new(213,53), new(210,61), new(208,54), new(200,62), new(203,55), new(188,68), new(190,64));
        a.Fill(snow, new(170,79), new(198,65), new(187,73), new(193,71), new(181,78), new(183,75));
        a.Fill(glacier, new(244,60), new(267,77), new(258,69), new(278,76), new(254,65));
    }

    private static void Skyline(Plate a, bool night)
    {
        var rng = new Random(98101);
        var ink = night ? 0x090f2b : 0x102840;
        var glint = night ? 0xffcb6e : 0xffb577;
        for (var tier = 0; tier < 2; tier++)
        for (var x = -3; x < 163;)
        {
            var w = rng.Next(5, 13);
            var h = 8 + (int)(MathF.Exp(-MathF.Pow((x - 98) / 37f, 2)) * rng.Next(18, 44)) + rng.Next(1, 9);
            var y = Math.Min(97, Horizon - h + tier * 10);
            var tint = tier == 0 ? (night ? 0x1c2a59 : 0x415177) : ink;
            a.Bar(tint, x, y, w, Horizon - y);
            a.Bar(tier == 0 ? 0xad6d79 : 0x354461, x + w - 2, y, 2, Horizon - y);
            if (rng.Next(3) == 0) a.Bar(tint, x + 1, y - 3, 3, 3);
            for (var k = x + 1; k < x + w - 2; k += 3)
            for (var j = y + 2; j < Horizon - 2; j += 4)
                if (rng.Next(4) != 0) a.Bar(rng.Next(4) == 0 ? glint : Glass, k, j, 1.6f, 1.6f);
            x += w + rng.Next(0, 3);
        }
        // Columbia Center's stepped roof and the copper crown of the old tower.
        a.Bar(ink, 94, 53, 8, 46);
        a.Bar(ink, 101, 56, 5, 45);
        a.Bar(TowerGlass, 99, 54, 2, 44);
        for (var y = 57; y < 93; y += 5) a.Bar(glint, 101, y, 3);
        a.Bar(0xc98272, 127, 72, 6, 28);
        a.Fill(ink, new(126,73), new(130,63), new(134,73));
        a.Bar(ink, 127, 75, 4, 23);
        a.Bar(ink, 0, 97, 170, 4);
        for (var x = 1; x < 170; x += 5) a.Bar(glint, x, 98, 2, 1.5f);

        Needle(a, ink, glint);
        // Only the Great Wheel's support and circular track belong on the static plate.
        a.Line(ink, 142, 100, WheelX, WheelY, 2);
        a.Line(ink, 156, 100, WheelX, WheelY, 2);
        for (var i = 0; i < 32; i++)
        {
            var (s, c) = MathF.SinCos(i * MathF.Tau / 32);
            var (nextS, nextC) = MathF.SinCos((i + 1) * MathF.Tau / 32);
            a.Line(0x90a9b3, WheelX + WheelRadius * c, WheelY + WheelRadius * s,
                WheelX + WheelRadius * nextC, WheelY + WheelRadius * nextS, 1);
        }
    }

    private static void Needle(Plate a, int ink, int glint)
    {
        a.Line(ink, 52, 99, 60, 63, 4);
        a.Line(ink, 70, 99, 62, 63, 4);
        a.Line(ink, 60, 66, 54, 45, 3);
        a.Line(ink, 62, 66, 68, 45, 3);
        a.Line(0xfe9074, 50, 98, 58, 64, 1);
        a.Line(0x60dfcf, 72, 98, 64, 64, 1);
        a.Line(0x60dfcf, 64, 64, 69, 48, 1);
        a.Bar(ink, 59, 44, 4, 55);
        a.Bar(glint, 61, 49, 1, 49);
        a.Bar(ink, 60, 28, 2, 15);
        a.Bar(0xff6346, 60, 27, 2, 2);
        a.Fill(ink, new(43,42), new(54,39), new(57,36), new(65,36), new(68,39), new(79,42), new(71,45), new(67,50), new(55,50), new(51,45));
        a.Bar(0xc14b34, 49, 40, 24, 2);
        a.Bar(0xfff2bf, 45, 42, 32, 2);
        a.Bar(ink, 44, 44, 34, 2);
        for (var x = 52; x < 72; x += 3) a.Bar(glint, x, 46, 2, 2);
        a.Bar(0x63ead7, 54, 49, 14);
    }
}
