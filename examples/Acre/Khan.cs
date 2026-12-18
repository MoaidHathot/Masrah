using static System.MathF;

namespace Masrah.Examples;

internal sealed partial class AcreArt
{
    private static void ClockTower(Plate a, bool night)
    {
        var lit = night ? 0xc58b69 : 0xffda88;
        var stone = night ? 0x79516a : 0xe8954a;
        var shaded = night ? 0x332444 : 0x8f493c;
        const int ink = 0x1c1a38;
        a.Bar(stone, -11, -47, 22, 47);
        a.Bar(shaded, 7, -47, 4, 47);
        a.Bar(lit, -11, -47, 3, 47);
        for (var y = -26; y < 0; y += 3) a.Bar(shaded, -9, y, 18);
        a.Bar(shaded, -13, -30, 26, 3);
        a.Bar(lit, -13, -30, 26, 1.5f);
        a.Bar(shaded, -12, -49, 24, 3);
        a.Bar(lit, -13, -49, 26);
        a.Bar(stone, -8, -57, 16, 8);
        for (var i = -5; i <= 5; i += 5) Arch(a, ink, i, -49, 1.6f, 7);
        a.Bar(lit, -10, -58, 20, 2);
        a.Fill(ink, new(-10, -58), new(-5, -60), new(0, -66), new(5, -60), new(10, -58));
        a.Disc(0xffd360, 0, -66, 1.6f);
        a.Disc(ink, 0, -38, 8);
        a.Disc(0xffefba, 0, -38, 6.5f);
        for (var i = 0; i < 12; i++) a.Disc(ink, 5.5f * Cos(i * PI / 6), -38 + 5.5f * Sin(i * PI / 6), .7f);
    }

    private static void ClockHands(Plate a, float phase)
    {
        var hour = 2.2f + phase;
        a.Line(0x1b2038, 0, -38, 3.8f * Sin(hour), -38 - 3.8f * Cos(hour), 1.5f);
        a.Line(0x1b2038, 0, -38, 5.6f * Sin(phase * 12), -38 - 5.6f * Cos(phase * 12), 1.2f);
    }

    private static void Palm(Plate a, float x, float y, float h, int color)
    {
        var crown = y - h;
        a.Line(color, x, y, x - 2, crown, 2.5f);
        for (var i = 0; i < 11; i++)
        {
            var angle = i * .51f - .9f;
            var dx = h * .62f * Cos(angle);
            var dy = h * .37f * Sin(angle);
            a.Fill(color, new(x - 2, crown), new(x + dx * .43f, crown - dy - h * .1f), new(x + dx, crown - dy + 5),
                new(x + dx * .47f, crown - dy + 2));
        }
    }

    private static void Courtyard(Sketch pen, bool night)
    {
        var a = new Plate(pen);
        var ink = night ? 0x100f2b : 0x482238;
        var stone = night ? 0x674868 : 0xd0894f;
        var sand = night ? 0x856071 : 0xf5bb70;
        var rim = night ? 0xd78853 : 0xffd897;
        var floor = night ? 0x503352 : 0xe2a364;
        var rng = new Random(1906);
        // Sunlit flagstones, lines receding toward a common vanishing point.
        a.Bar(floor, 0, 125, 320, 60);
        for (var i = -10; i <= 10; i++) a.Line(stone, 160 + i * 10, 125, 160 + i * 31, 180, 1.3f);
        foreach (var y in new[] { 131, 137, 145, 156, 171 }) a.Bar(stone, 0, y, 320, 1.3f);
        a.Fill(ink, new(0, 127), new(138, 127), new(63, 180), new(0, 180));
        a.Fill(ink, new(320, 127), new(198, 127), new(313, 180), new(320, 180));
        a.Fill(0x163956, new(160, 134), new(230, 155), new(160, 178), new(90, 155));
        a.Fill(0x288888, new(160, 136), new(221, 155), new(160, 175), new(99, 155));
        for (var i = 0; i < 8; i++)
        {
            var phi = i * PI / 4;
            a.Fill(0xffc671, new(160, 155), new(160 + 22 * Cos(phi - .47f), 155 + 7 * Sin(phi - .47f)),
                new(160 + 49 * Cos(phi), 155 + 15 * Sin(phi)), new(160 + 22 * Cos(phi + .47f), 155 + 7 * Sin(phi + .47f)));
        }
        a.Fill(0xb54435, new(140, 155), new(160, 148), new(180, 155), new(160, 162));

        // The courtyard's two stories and dark granite shafts. The central
        // opening doubles as the pivot for the next camera transition.
        ClockTower(new Plate(pen, 160, 78, 1.09f), night);
        a.Bar(stone, 57, 63, 206, 66);
        for (var y = 65; y < 128; y += 5)
            for (var x = 57; x < 263; x += 9)
                a.Bar(Masonry(night, rng.Next(5)), x, y, 8, 4);
        foreach (var y in new[] { 63, 91, 127 })
        {
            a.Bar(ink, 55, y, 210, 4);
            a.Bar(rim, 55, y, 210, 1.5f);
        }
        for (var x = 70; x <= 250; x += 20)
        {
            Arch(a, rim, x, 91, 9.5f, 22);
            Arch(a, ink, x, 91, 7.6f, 20);
            Arch(a, night ? 0x3a2345 : 0x803541, x, 91, 5, 15);
            a.Bar(0x126272, x - 3, 81, 6, 9);
            if (x is 150 or 170) continue;
            Arch(a, sand, x, 127, 11, 31);
            Arch(a, ink, x, 127, 9, 28);
            a.Bar(night ? 0x42203a : 0x78383a, x - 6, 112, 12, 14);
            a.Bar(ink, x, 112, 1, 14);
            Column(a, x - 10, 127, 19, stone, rim);
        }
        a.Bar(sand, 140, 61, 40, 67);
        a.Bar(rim, 138, 61, 44, 3);
        Arch(a, ink, 160, 128, 16, 50);
        Arch(a, stone, 160, 128, 13, 46);
        Arch(a, 0x10172f, 160, 128, 11, 43);
        Arch(a, 0x135364, 160, 127, 7, 28);
        Arch(a, night ? 0x259eaa : 0x2dbfc3, 160, 126, 4, 19);
        for (var i = 0; i < 3; i++) a.Bar(rim, 151 - i * 2, 127 + i * 2, 18 + i * 4, 1.4f);
        // Foreshortened wings rise toward the outer edges.
        foreach (var side in new[] { -1, 1 })
        {
            var outer = 160 + 160 * side;
            var inner = 160 + 100 * side;
            a.Fill(stone, new(outer, 16), new(inner, 63), new(inner, 131), new(outer, 166));
            a.Line(rim, outer, 16, inner, 63, 4);
            a.Line(ink, outer, 74, inner, 92, 5);
            a.Line(rim, outer, 71, inner, 90, 2);
            for (var i = 0; i < 3; i++)
            {
                var x = inner + side * (7 + i * 14 + i * i * 3);
                var w = 7 + i * 3;
                var h = 32 + i * 17;
                var bottom = 133 + i * 12;
                Arch(a, rim, x, bottom, w + 1, h + 3);
                Arch(a, ink, x, bottom, w - 1, h);
                Arch(a, ink, x, 89 - i * 6, w - 1, 24 + i * 8);
                Column(a, x - side * w, bottom, h * .57f, stone, rim);
            }
            Palm(a, 160 + side * 84, 70, 27, ink);
        }
        // Cascading bougainvillea, and woven rugs hanging from the balcony.
        for (var i = 0; i < 185; i++)
        {
            var x = rng.Next(62);
            var y = rng.Next(24) + x * .48f;
            a.Disc(i % 4 == 0 ? 0xc02960 : i % 7 == 0 ? 0xff6f7f : 0x123540, i % 2 == 0 ? x : 320 - x, y, rng.Next(2, 6));
        }
        foreach (var x in new[] { 78, 116, 205, 232 })
        {
            a.Bar(x % 3 == 0 ? 0x087879 : 0xa62c31, x, 87, 12, 18);
            a.Bar(0xffb550, x, 89, 12, 1.5f);
            a.Bar(0xffb550, x, 102, 12, 1.5f);
            a.Fill(0xf8b854, new(x + 6, 92), new(x + 10, 96), new(x + 6, 100), new(x + 2, 96));
            a.Disc(0x491936, x + 6, 96, 1.8f);
        }
    }

    private static void Column(Plate a, float x, float y, float height, int stone, int rim)
    {
        a.Bar(0x26213c, x - 2, y - height, 4, height);
        a.Bar(0x886064, x - 2, y - height, 1, height);
        a.Bar(stone, x - 3, y - 3, 6, 3);
        a.Bar(rim, x - 4, y - height, 8, 2);
    }

    private static void Khan(Sketch pen, float phase, float dark, bool lit)
    {
        var a = new Plate(pen);
        ClockHands(new Plate(pen, 160, 78, 1.09f), phase);
        Birds(a, phase, 14, 5);
        if (lit) a.Glow(0xffbd69, 160, 37, 10, .15f + .28f * dark);
        for (var i = 0; i <= 16; i++)
        {
            var x = i * 20;
            var y = 19 + 40 * Sin(PI * i / 16);
            if (i > 0) a.Line(0x331e39, x - 20, 19 + 40 * Sin(PI * (i - 1) / 16), x, y, 1);
            if (i % 2 == 0) continue;
            var swing = .17f * Sin(phase * 3 + i);
            Lamp(new Plate(pen, x - 5 * swing, y + 6, .46f, swing), phase + i, lit, .46f);
        }
        for (var i = 0; i < 10; i++)
        {
            var x = 70 + 20 * i;
            if (x is 150 or 170) continue;
            Lamp(new Plate(pen, x, 110, .34f), phase + i, lit, .34f);
            if (lit) a.Glow(0xff841d, x, 119, 10, .22f + .43f * dark);
        }
        if (lit)
            for (var i = 0; i < 56; i++)
            {
                var x = 27 + i * 79 % 265 + Sin(i + phase * 2) * 6;
                var y = 141 - (i * 71 + phase * 89 / Tau) % 89;
                a.Glow(0xffd878, x, y, 1.2f, .56f * (1 + Cos(i + phase * 7)));
            }
        // A courtyard cat crosses the light, lifting its paws and curling its tail.
        var cat = new Plate(pen, -31 + 382 * ((phase / Tau + .14f) % 1), 151 + 7 * Sin(phase), .90f);
        const int fur = 0x151428;
        cat.Fill(fur, new(-12, -8), new(-9, -14), new(5, -14), new(12, -19), new(14, -6), new(-6, -4));
        cat.Disc(fur, 12, -16, 6);
        cat.Fill(fur, new(7, -19), new(7, -25), new(11, -21), new(16, -25), new(16, -19));
        cat.Disc(0xffce63, 15, -16, 1);
        for (var i = 0; i < 4; i++)
        {
            var x = i < 2 ? -8 : 9;
            var step = Sin(phase * 26 + i * PI + (i > 1 ? 1 : 0));
            cat.Line(fur, x, -7, x + 4 * step, 0, 2.2f);
        }
        cat.Line(fur, -10, -9, -18, -14, 3);
        cat.Line(fur, -18, -14, -20, -24, 3);
        cat.Line(fur, -20, -24, -15 + 3 * Sin(phase * 5), -27, 3);
        Hanging(pen, 28, 72, 1.54f, phase, lit);
        Hanging(pen, 293, 58, 1.29f, phase, lit);
    }
}
