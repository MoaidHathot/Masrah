using static System.MathF;

namespace Masrah.Examples;

internal sealed partial class Bay
{
    private void Pod(Sketch sketch, float phase, float cut, bool night)
    {
        var art = new Plate(sketch);
        var dive = Math.Clamp((94 - cut) / 104, 0, 1);
        var rim = night ? 0x599dca : 0x95e3d0;
        var surface = Max(0, cut);
        // Suspended particles and a school of salmon moving against the current.
        for (var i = 0; i < 86; i++)
        {
            var x = i * 97 % 320 + 3 * Sin(phase + i);
            var y = 180 - (i * 47 + phase * 180 / Tau) % 180;
            if (y > surface + 5) art.Bar(i % 5 == 0 ? 0x86e3c9 : 0x398ea3, x, y, 1);
        }
        for (var i = 0; i < 16; i++)
        {
            var x = (201 + i * 37 % 98 + 340 * phase / Tau) % 340 - 10;
            var y = cut + 17 + 21 * dive + i * 17 % 18 + 2 * Sin(phase * 3 + i);
            var a = new Plate(sketch, x, y, .49f + .19f * (i % 3));
            a.Fill(i % 3 == 0 ? 0xff9e5d : 0xfed184, new(-8,-3), new(-4,-1), new(0,-2), new(5,-1), new(7,0),
                new(2,2), new(-4,1), new(-8,3), new(-7,0));
            if (a.Fine)
            {
                a.Fill(0xeb8047, new(-3,-1.4f), new(-2,-3.1f), new(1,-1.5f));
                a.Fill(0xffefbd, new(-5,0), new(5,.2f), new(2,1.6f));
                a.Disc(0x143b54, 4, -.2f, .54f);
            }
        }
        // Travel one full width per cycle. The maximum speed adjustment (46)
        // is smaller than 320 / tau, so both left-facing animals always advance.
        var x1 = 121 - 320 * phase / Tau + 46 * (Sin(phase + 1) - Sin(1));
        var y1 = Max(cut + 42, 88 + cut * .49f) + 3 * Sin(2 * phase);
        var size = .87f + dive * .29f;
        var x2 = x1 + 114;
        var y2 = y1 + 16 + dive * 31 + 3 * Sin(phase * 4);
        Animal = new(x1, y1, 72 * size, 21 * size);
        Calf = new(x2, y2, 41 * size, 14 * size);
        // Draw the adjacent copy only where the silhouette crosses the seam.
        for (var wrap = 0; wrap <= 320; wrap += 320)
        {
            if (x1 + wrap is > -105 and < 425)
                Orca(new Plate(sketch, x1 + wrap, y1, size, .035f + .07f * Sin(phase * 2), 9 * Sin(phase * 4)), night);
            if (x2 + wrap is < -70 or > 380) continue;
            Orca(new Plate(sketch, x2 + wrap, y2, size * .56f, .18f * Cos(phase * 3), 11 * Sin(phase * 6)), night);
            for (var i = 0; i < 11; i++)
            {
                var age = (i * .255f + phase * 3 / Tau) % 1;
                var x = x2 + wrap + size * (28 + 27 * age) + 2 * Cos(phase + i);
                var y = y2 - age * 27 + 3 * Sin(i);
                if (y <= cut + 3) continue;
                if (art.Fine)
                {
                    float radius = .52f + .6f * (i % 2);
                    art.Disc(rim, x, y, radius);
                    if (radius > 1) art.Disc(0x187d97, x, y, radius * .7f);
                    art.Disc(0xd2fff0, x - radius * .38f, y - radius * .42f, .24f);
                }
                else art.Bar(rim, x, y, 1 + i % 2);
            }
        }

        // A near, dark silhouette and a softer layer behind it frame the animals.
        for (var i = 0; i < 24; i++)
        {
            var x = i * 47 % 319;
            var h = (6 + 25 * Pow(Abs(x - 160) / 160f, 3) + i % 6) * (1 + .5f * dive);
            h = Min(h, 175 - surface);
            if (h < 0) continue;
            var c = i % 2 == 0 ? 0x0a3652 : 0x0d435c;
            art.Fill(c, new(x - 17,181), new(x - 4,181 - h * .6f), new(x + 2,181 - h), new(x + 9,181 - h * .6f), new(x + 18,181));
        }
        for (var i = 0; i < 12; i++)
        {
            var h = Min((174 - surface) * .86f, (22 + i * 31 % 52) * (1 + .7f * dive));
            if (h < 4) continue;
            var x = i % 2 == 0 ? 3 + i * 4 : 326 - i * 3;
            Kelp(art, x, h, phase * 2 + i, i % 3 == 0 ? 0x075165 : 0x061c33);
        }
    }

    // A longer route than the camera tour: successive flyovers catch different
    // animals. Each pair is the apex X and the surface Y in the bay illustration.
    private static readonly (float X, float Surface)[] BreachSites =
    [
        (223, 155), (92, 144), (261, 130), (149, 166), (66, 127), (233, 161), (164, 137)
    ];

    private void Jump(Sketch sketch, double seconds, float phase, float shift, bool night)
    {
        const double interval = 20d / 3;
        var pass = (long)Math.Floor(seconds / interval + .5);
        var t = (float)(seconds - pass * interval);
        if (t < -1.5f || t > 2.9f) return;
        var site = BreachSites[(pass % BreachSites.Length + BreachSites.Length) % BreachSites.Length];
        // Check the ferry once at the apex, so the chosen site never slides
        // sideways mid-jump or puts the orca on the passenger deck.
        if (Abs(site.X - FerryX(pass * interval)) < 65) site.X += site.X > 160 ? -98 : 98;
        // Perspective: approach the horizon and the animal, arc, horizontal
        // speed, spray and wake all shrink together about the same contact point.
        var size = (site.Surface - Horizon) / 54;
        var water = site.Surface - shift;
        if (t < 1.5f)
        {
            var x = site.X - 26 * t * size;
            var y = water + (35 * t * t - 24) * size;
            var top = y - 26 * size;
            var bottom = Min(water, y + 26 * size);
            if (top < bottom) Breach = new(x, (top + bottom) / 2, 38 * size, (bottom - top) / 2);
            var wake = (int)Round(water * Height / 180);
            Orca(new Plate(sketch, x, y, .71f * size, .68f - .68f * t, 5 * Sin(phase * 9), clipBottom: wake), night, size < .7f);
        }
        var splash = new Plate(sketch, site.X, water, size);
        Spray(splash, 26, t + 1.03f, 1, night);
        Spray(splash, -19, t - .61f, 1.35f, night);
    }

    private static void Spray(Plate a, float origin, float elapsed, float power, bool night)
    {
        if (elapsed < 0 || elapsed > 2.25f) return;
        var foam = night ? 0xaafcf8 : 0xf7ffde;
        for (var i = 0; i < 86; i++)
        {
            var age = elapsed - (i * 47 % 83) * .004f;
            var speed = (26 + i * 37 % 68) * power;
            var height = age * (speed - 78 * age);
            if (age <= 0 || height <= 0) continue;
            var side = (i & 1) == 0 ? -1 : 1;
            var x = origin + side * (7 + i % 12 + age * (9 + i * 13 % 38));
            var y = 1 - height;
            var ink = i % 3 == 0 ? 0x65d6cd : foam;
            if (i % 5 == 0) a.Line(ink, x, y, x - side * 1.3f, y + (speed - 156 * age) * .045f, 1.5f);
            else if (a.Fine) a.Disc(ink, x, y, i % 3 == 1 ? .95f : .53f);
            else a.Bar(ink, x, y, i % 3 == 1 ? 2 : 1, 1.5f);
        }
        var fade = (1 - elapsed / 2.25f) * Min(1, elapsed / .14f);
        for (var i = 0; i < 38; i++)
        {
            var r = 12 + elapsed * 21 + i % 8;
            var x = origin + Cos(i * 2.4f) * r;
            var y = 1 + Sin(i * 2.4f) * r * .15f;
            a.Ripple(Rgb.Hex(i % 3 == 0 ? 0x55cbc6 : foam).ToVector(), x, y, (4 + i % 8) * fade, fade);
        }
    }

    private static void Kelp(Plate art, float x, float h, float phase, int color)
    {
        var prevX = x;
        const int steps = 8;
        for (var i = 1; i <= steps; i++)
        {
            var y = 180 - i * h / steps;
            var u = x + 6 * Sin(phase + i * .74f) * i / steps;
            art.Line(color, prevX, y + h / steps, u, y, 2);
            var side = i % 2 == 0 ? 1 : -1;
            var size = Min(12, h * .18f);
            art.Fill(color, new(u,y), new(u + side * size * .27f,y - size * .53f),
                new(u + side * size,y - size * .8f), new(u + side * size * .54f,y - size * .18f));
            if (art.Fine) art.Line(0x106174, u, y, u + side * size * .76f, y - size * .56f, .36f);
            prevX = u;
        }
    }

    private static void Orca(Plate a, bool night, bool distant = false)
    {
        var ink = distant && !night ? 0x142e47 : 0x030e24;
        var white = night ? 0xb5e8ed : 0xfff3d8;
        var shadow = night ? 0x629bc5 : 0x95d7d4;
        // Far flipper, then a continuous outline from the rounded melon to the flukes.
        a.Fill(0x0d354d, new(-38,7), new(-31,17), new(-35,24), new(-42,23), new(-49,13));
        a.Fill(ink, new(-73,1), new(-72,-4), new(-68,-9), new(-58,-13), new(-43,-16), new(-21,-17),
            new(-13,-18), new(-10,-21), new(-5,-31), new(1,-38), new(5,-40), new(4,-31), new(6,-20), new(9,-15),
            new(20,-13), new(42,-7), new(59,-4), new(64,-4), new(68,-10), new(79,-15), new(77,-9), new(72,0),
            new(79,8), new(82,13), new(74,12), new(65,7), new(62,3), new(48,4), new(27,8), new(3,15),
            new(-16,17), new(-36,16), new(-54,13), new(-66,9), new(-72,5));
        a.Fill(0x18506c, new(-70,-6), new(-58,-13), new(-43,-16), new(-21,-17), new(-13,-18), new(-17,-15),
            new(-44,-14), new(-59,-11));
        a.Fill(0x23607a, new(-12,-19), new(-5,-31), new(1,-38), new(5,-40), new(0,-34), new(-6,-23));
        // Grey saddle, white eye patch, chin and the curling white flank marking.
        a.Fill(0x43758b, new(6,-16), new(22,-13), new(37,-8), new(25,-10), new(18,-9), new(12,-6), new(9,-7));
        a.Fill(white, new(-55,-2), new(-52,-6), new(-42,-10), new(-34,-10), new(-33,-8), new(-41,-3), new(-50,-1));
        a.Fill(white, new(-72,3), new(-61,5), new(-43,3), new(-29,5), new(-16,10), new(-5,10), new(9,7),
            new(23,0), new(32,-1), new(28,1), new(22,6), new(36,6), new(5,14), new(-12,16), new(-34,15),
            new(-51,13), new(-66,9));
        a.Fill(shadow, new(-67,8), new(-41,12), new(-11,13), new(16,9), new(6,14), new(-15,17), new(-35,16), new(-54,13));
        a.Fill(ink, new(-40,4), new(-26,5), new(-20,12), new(-11,22), new(-10,27), new(-15,30),
            new(-23,29), new(-31,24), new(-38,14));
        a.Fill(0x174462, new(-37,9), new(-30,22), new(-19,29), new(-25,28), new(-34,22));
        a.Disc(0x90c3cf, -58, 0, .95f);
        if (a.Fine)
        {
            // Edge light on the back and fluke, a mouth crease and an eye glint.
            a.Line(0x36809a, -58, -12.8f, -43, -15.6f, .55f);
            a.Line(0x36809a, -43, -15.6f, -21, -16.6f, .55f);
            a.Line(0x347792, 64, -3.9f, 68, -9.7f, .55f);
            a.Line(0x347792, 68, -9.7f, 78, -14.5f, .55f);
            a.Line(0x347792, -70, 2.9f, -61, 4.5f, .58f);
            a.Line(0x347792, -61, 4.5f, -52, 3.5f, .58f);
            a.Disc(ink, -58, 0, .71f);
            a.Disc(white, -58.33f, -.34f, .26f);
        }
    }
}
