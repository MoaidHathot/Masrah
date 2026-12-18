using System.Numerics;
using static System.MathF;

namespace Masrah.Examples;

internal sealed partial class AcreArt
{
    private const int Quay = 115;

    private static void Waterfront(Sketch pen, bool night)
    {
        var a = new Plate(pen);
        var rng = new Random(1781);
        var ink = night ? 0x121932 : 0x48293c;
        var glow = night ? 0xffbf64 : 0xffe398;
        var stone = night ? 0x896779 : 0xffcf88;
        // Receding headlands, then the offshore rocks below the harbor light.
        a.Fill(night ? 0x4a5489 : 0xcd7066, new(0, 91), new(15, 88), new(55, 98), new(77, 105), new(90, 103),
            new(110, 95), new(136, 88), new(146, 120), new(0, 120));
        a.Fill(ink, new(0, 94), new(31, 94), new(50, 102), new(58, 110), new(62, 111), new(76, 115), new(0, 118));
        a.Bar(night ? 0x513f63 : 0xb65943, 0, 89, 44, 13);
        a.Bar(stone, 0, 88, 45, 2);
        for (var i = 0; i < 8; i++) a.Bar(ink, 1 + 6 * i, 88, 3, 2);
        Lighthouse(new Plate(pen, 33, 88), night);

        // Al-Jazzar's green dome and slender minaret rise above warm, flat roofs.
        for (var x = 103; x < 320; x += rng.Next(10, 20))
        {
            var y = rng.Next(63, 85);
            a.Bar(night ? 0x3d365c : 0xc96554, x, y, 21, 37);
            if (rng.Next(3) == 0) a.Disc(night ? 0x384266 : 0xf0a568, x + 8, y, 7);
        }
        Mosque(new Plate(pen, 228, 66), night);
        for (var tier = 0; tier < 2; tier++)
            for (var x = 108; x < 325;)
            {
                var w = rng.Next(11, 28);
                var y = rng.Next(68, 84) + 10 * tier;
                var tint = (night, rng.Next(3)) switch
                {
                    (true, 0) => 0x49375a,
                    (true, 1) => 0x785060,
                    (true, _) => 0x34466a,
                    (false, 0) => 0xf4b56c,
                    (false, 1) => 0xe0854e,
                    _ => 0xffdc9d
                };
                a.Bar(tint, x, y, w, 108 - y);
                a.Bar(night ? 0x232445 : 0xa54c3e, x + w - 4, y, 4, 108 - y);
                a.Bar(stone, x - 1, y - 1, w + 2, 2);
                if (rng.Next(3) == 1) a.Bar(tint, x + 2, y - 5, w / 2, 5);
                for (var k = x + 3; k < x + w - 4; k += 6)
                {
                    var lamp = rng.Next(3) != 0 && night;
                    Arch(a, lamp ? glow : 0x18405a, k, y + 10, 1.7f, 6);
                    a.Bar(ink, k - 2, y + 10, 4);
                }
                x += w;
            }
        ClockTower(new Plate(pen, 141, 92, .83f), night);
        Palm(a, 174, 89, 22, ink);
        Palm(a, 270, 92, 27, ink);

        // Honey-colored sea wall, staggered stone courses, arched openings and parapet.
        a.Bar(ink, 99, 93, 221, 22);
        for (var j = 0; j < 5; j++)
            for (var x = 99 - j % 2 * 5; x < 320; x += 10)
                a.Bar(Masonry(night, rng.Next(5)), x, 94 + j * 4, 9.7f, 3.7f);
        a.Bar(stone, 98, 92, 222, 2);
        for (var x = 98; x < 320; x += 9) a.Bar(stone, x, 89, 5, 4);
        for (var x = 117; x <= 250; x += 22)
        {
            Arch(a, stone, x, 115, 8, 17);
            Arch(a, ink, x, 115, 6, 15);
            a.Bar(night ? glow : 0x155270, x - 3, 106, 6, 8);
        }
        a.Bar(ink, 96, 113, 224, 3);
        a.Fill(night ? 0x493450 : 0x994531, new(268, 87), new(276, 85), new(310, 85), new(318, 87), new(320, 116), new(266, 116));
        a.Bar(night ? 0x745366 : 0xcc7a43, 270, 87, 28, 27);
        a.Bar(stone, 268, 87, 11, 26);
        for (var y = 91; y < 114; y += 5) a.Bar(ink, 268, y, 44, 1);
        a.Bar(stone, 266, 85, 53, 3);
        for (var x = 266; x < 320; x += 9) a.Bar(stone, x, 81, 5, 5);
        for (var x = 274; x < 315; x += 12) a.Bar(ink, x, 94, 3, 6);
        a.Bar(ink, 265, 112, 55, 4);

        // The port is painted in broken horizontal facets. The gilded path to the
        // sun is part of the plate; only its small moving crests change each frame.
        var p = pen.Surface;
        var shore = (int)Round(p.Height * Quay / 180f);
        for (var y = shore; y < p.Height; y++)
        {
            var z = (float)(y - shore) / (p.Height - shore);
            var water = Vector3.Lerp(night ? new(.09f, .32f, .51f) : new(.05f, .66f, .69f), new(.018f, .085f, .21f), Sqrt(z));
            var row = p.Row(y);
            for (var x = 0; x < p.Width;)
            {
                var n = Math.Min(p.Width - x, rng.Next(2, 6) + (int)(z * 6));
                var rx = Math.Clamp(x + rng.Next(-5, 6), 0, p.Width - 1);
                var ry = Math.Max(0, shore - 1 - (int)((y - shore) * .93f) - rng.Next(5));
                var c = Vector3.Lerp(water, p.Pixels[ry * p.Width + rx], (.53f - .4f * z) * rng.NextSingle());
                var distance = Abs((x + n * .5f) * 320 / p.Width - 84);
                if (distance < 6 + rng.NextSingle() * (14 + 27 * z))
                    c = Vector3.Lerp(c, Rgb.Hex(night ? 0x77d9df : 0xffac51).ToVector(), .34f + .52f * rng.NextSingle());
                row.Slice(x, n).Fill(c * (.88f + .23f * rng.NextSingle()));
                x += n;
            }
        }
    }

    private static int Masonry(bool night, int i) => (night, i) switch
    {
        (true, 0) => 0x745265,
        (true, 1) => 0x563c5a,
        (true, 2) => 0x463954,
        (true, _) => 0x68425d,
        (false, 0) => 0xfdbd71,
        (false, 1) => 0xe09a57,
        (false, 2) => 0xb96a3a,
        _ => 0xd78849
    };

    private static void Lighthouse(Plate a, bool night)
    {
        const int ink = 0x172642;
        var white = night ? 0x94adbd : 0xffedbd;
        a.Bar(white, -6, -29, 12, 29);
        for (var i = 0; i < 4; i++) a.Bar(ink, i % 2 == 0 ? -6 : 0, -28 + i * 7, 6, 7);
        a.Bar(ink, -9, -31, 18, 3);
        a.Bar(ink, -5, -39, 10, 9);
        a.Bar(0xffec87, -3, -38, 6, 6);
        a.Fill(ink, new(-7, -39), new(0, -45), new(7, -39));
        a.Line(ink, 0, -45, 0, -51);
        a.Bar(white, 6, -8, 10, 8);
        a.Bar(ink, 8, -6, 4, 6);
    }

    private static void Mosque(Plate a, bool night)
    {
        var highlight = night ? 0xa7aec4 : 0xffdf9b;
        var stone = night ? 0x655782 : 0xf3ac6a;
        var shade = night ? 0x2e305d : 0xaa5345;
        var green = night ? 0x117278 : 0x0c9677;
        // Dome, copper ribs and finial.
        a.Disc(green, 0, 0, 28);
        a.Fill(0x09465b, new(-2, -28), new(10, -26), new(19, -20), new(26, -11), new(29, 0), new(13, 0), new(11, -15));
        a.Fill(night ? 0x4cc6af : 0x7bd497, new(-3, -28), new(-12, -21), new(-18, -10), new(-19, 0), new(-28, 0), new(-25, -12), new(-18, -21), new(-10, -26));
        a.Line(0x135e58, 0, -27, -7, -14, 1.6f);
        a.Line(0x135e58, -7, -14, -9, 0, 1.6f);
        a.Line(0x155657, 0, -27, 4, 0, 1.6f);
        a.Line(0xf4bf56, 0, -28, 0, -36, 2);
        a.Disc(0xffd967, 0, -35, 2);
        a.Bar(stone, -30, -1, 60, 32);
        a.Bar(shade, 14, 0, 16, 28);
        a.Bar(highlight, -31, -2, 62, 3);
        for (var x = -24; x < 30; x += 8) Arch(a, 0x22334b, x, 10, 2, 8);
        // The minaret's needle-like roof and projecting balcony.
        a.Bar(stone, -45, -31, 9, 65);
        a.Bar(highlight, -45, -31, 3, 65);
        a.Bar(shade, -38, -31, 3, 64);
        a.Bar(shade, -48, -27, 15, 4);
        a.Bar(highlight, -49, -29, 17, 3);
        a.Bar(stone, -44, -39, 7, 10);
        a.Bar(shade, -40, -37, 2, 7);
        a.Fill(0x104f55, new(-46, -39), new(-40.5f, -55), new(-35, -39));
        a.Disc(0xffda70, -40.5f, -56, 1.7f);
    }

    private static void Port(Sketch pen, float phase, float dark, bool lit)
    {
        var a = new Plate(pen);
        var p = pen.Surface;
        Birds(a, phase, 19, 7);
        ClockHands(new Plate(pen, 141, 92, .83f), phase);
        if (lit)
        {
            a.Glow(0xffc575, 33, 53, 7, .61f + .25f * Cos(phase * 6));
            a.Glow(0xffcc83, 188, 39, 5, .45f);
            for (var i = 0; i < 7; i++) a.Glow(0xff922a, 117 + 22 * i, 109, 5, .22f + .53f * dark);
            // An angled, warm shaft of light across the entrance to the harbor.
            var axis = .07f + .16f * Sin(phase * 3);
            for (var x = (int)(38 * p.Width / 320f); x < 113 * p.Width / 320; x++)
            {
                var u = x * 320f / p.Width - 33;
                var y0 = (53 + u * axis) * p.Height / 180;
                var r = (2 + u * .085f) * p.Height / 180;
                for (var y = (int)(y0 - r); y < y0 + r; y++)
                    p.Blend(x, y, new(1, .86f, .47f), (.22f + dark * .56f) * (1 - u / 80) * Max(0, 1 - Abs(y - y0) / r));
            }
        }
        // Sample the light above the quay along a broken vertical path. The
        // reflected arch and boat lights stay tied to their sources.
        for (var i = 0; i < 7; i++)
        {
            var lampX = 117 + 22 * i;
            var lamp = p.Pixels[(int)(109 * p.Height / 180f) * p.Width + lampX * p.Width / 320];
            for (var j = 0; j < 15; j++)
            {
                var wave = Sin(phase * 5 + i * 3 + j * 2.65f);
                var x = lampX + (1.4f + j * .23f) * wave;
                a.Ripple(lamp, x - 2, 117 + 1.3f * j, 3 + 2 * wave, (.72f - .04f * j) * (.8f + .2f * wave));
            }
        }
        for (var i = 0; i < 185; i++)
        {
            var w = phase * (i % 5 + 3) + i * 2.37f;
            var flash = Max(0, Sin(w));
            if (flash <= 0) continue;
            var x = i * 71 % 320 + 5 * Cos(w);
            var y = Quay + 2 + i * 43 % 62 + .6f * Cos(w + i);
            var light = Abs(x - 83) < 24 ? new Vector3(1, .94f, .64f) : new Vector3(.36f, .91f, .87f);
            a.Ripple(light, x, y, 2 + 6 * flash, .82f * flash * flash);
        }
        var boat = -45 + 410 * ((phase / Tau + .317f) % 1);
        var swell = Sin(phase * 7);
        Sailboat(new Plate(pen, boat, 143 + 1.2f * swell, .93f, .045f * Cos(phase * 5)), lit);
        Wake(a, boat, 144 + swell, phase, lit);
        var moored = 223 + 3 * Sin(phase * 2);
        FishingBoat(new Plate(pen, moored, 161 + 1.5f * Sin(phase * 6), 1, .026f * Sin(phase * 5)), lit);
        Wake(a, moored, 162 + 1.5f * Sin(phase * 6), phase * 2, lit);
        // Near quay with a loop of rope around two bollards.
        a.Fill(0x1c1830, new(0, 155), new(17, 161), new(65, 180), new(0, 180));
        a.Line(0xb96941, 0, 154, 65, 180, 3);
        for (var i = 0; i < 2; i++)
        {
            var x = 10 + 34 * i;
            var y = 140 + 17 * i;
            a.Bar(0x241d31, x, y, 7, 24);
            a.Bar(0xf09545, x, y, 7, 3);
            a.Bar(0xcc7940, x - 1, y + 6, 10, 2);
        }
        a.Line(0xefaa58, 14, 147, 25, 164, 2);
        a.Line(0xefaa58, 25, 164, 47, 164, 2);
        Hanging(pen, 303, 38, 1.05f, phase, lit);
    }

    private static void Sailboat(Plate a, bool lit)
    {
        const int dark = 0x20233b;
        a.Line(dark, 0, 0, 0, -54, 2);
        a.Fill(0xffedbd, new(-3, -51), new(-8, -20), new(-26, -10), new(-3, -10));
        a.Fill(0xef9e53, new(2, -43), new(25, -12), new(3, -12));
        a.Fill(0xe85b2d, new(0, -54), new(-12, -51), new(0, -48));
        a.Fill(dark, new(-30, -9), new(33, -9), new(20, 0), new(-19, 0));
        a.Line(0xe16b30, -26, -7, 29, -7, 2);
        if (lit) a.Glow(0xffd885, 0, -9, 4, 1);
    }

    private static void FishingBoat(Plate a, bool lit)
    {
        const int ink = 0x111f38, red = 0xd53632;
        a.Line(ink, -25, -10, -25, -52, 2);
        a.Line(ink, -25, -49, 36, -10);
        a.Line(ink, -25, -50, -45, -13);
        a.Fill(red, new(-25, -52), new(-13, -49), new(-25, -46));
        a.Fill(0xe18a42, new(-9, -30), new(22, -30), new(27, -10), new(-12, -10));
        a.Fill(0xffdb85, new(-9, -30), new(8, -30), new(9, -10), new(-12, -10));
        for (var i = 0; i < 3; i++) a.Fill(ink, new(i * 10 - 7, -26), new(i * 10, -26), new(i * 10 + 1, -19), new(i * 10 - 7, -19));
        a.Line(ink, -14, -32, 26, -32, 4);
        a.Line(0x19b8bf, -12, -33, 25, -33, 2);
        a.Fill(ink, new(-52, -15), new(-29, -10), new(37, -12), new(50, -17), new(39, 0), new(-34, 0));
        a.Fill(0x008eae, new(-48, -11), new(-24, -7), new(43, -10), new(39, -3), new(-36, -3));
        a.Line(0xffde8a, -44, -9, 43, -12, 2);
        a.Line(red, -35, -1, 39, -1, 3);
        for (var i = 0; i < 3; i++)
        {
            a.Disc(ink, 6 + i * 13, -8, 4);
            a.Disc(0x1686a0, 6 + i * 13, -8, 1.7f);
        }
        if (!lit) return;
        a.Glow(0xffb02e, -25, -41, 4, 1.1f);
        a.Glow(0xfacc66, -4, -22, 6, .9f);
    }

    private static void Wake(Plate a, float x, float y, float phase, bool lit)
    {
        for (var i = 0; i < 25; i++)
        {
            var wave = Sin(i * 1.8f + phase * 5);
            var u = i * 29 % 71 - 36;
            var water = lit && Abs(u) < 7 ? new Vector3(1, .65f, .14f) : new Vector3(.01f, .07f, .17f);
            a.Ripple(water, x + u + wave * 3, y + i % 14, 12 + 4 * wave, .9f - .048f * (i % 14));
        }
        a.Ripple(new(.89f, .98f, .75f), x - 29, y, 49, .53f);
    }
}
