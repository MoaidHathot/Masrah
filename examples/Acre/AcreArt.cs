using System.Numerics;
using static System.MathF;

namespace Masrah.Examples;

// The historic buildings are painted once in two lights. Moving subjects and
// reflections are drawn after interpolation, so the lanterns can light up at dusk.
internal sealed partial class AcreArt(int columns, int rows)
{
    public int Columns => columns;
    public int Rows => rows;
    private readonly Sketch picture = new(new PixelSurface(columns, rows));
    private readonly PixelSurface?[,] plates = new PixelSurface?[2, 2];
    private Sketch? incoming;
    private Vault? tunnel;

    public PixelSurface Draw(AcreStop from, AcreStop to, float progress, float time, float darkness,
        bool lamps, bool serial, Vector2 pointer)
    {
        var phase = time * Tau / 20;
        var moving = from != to && progress < 1;
        Paint(picture, moving ? from : to, phase, darkness, lamps, serial, pointer);
        if (moving && progress > 0)
        {
            incoming ??= new(new PixelSurface(columns, rows));
            Paint(incoming, to, phase, darkness, lamps, serial, pointer);
            Portal(picture.Surface, incoming.Surface, progress);
        }
        return picture.Surface;
    }

    private void Paint(Sketch pen, AcreStop view, float phase, float darkness, bool lit, bool serial, Vector2 pointer)
    {
        var p = pen.Surface;
        if (view == AcreStop.Tunnel)
        {
            tunnel ??= new Vault(p.Width, p.Height);
            tunnel.Draw(pen, phase, darkness, lit, serial, pointer);
            return;
        }
        if (darkness is 0 or 1) Background(view, darkness == 1).Pixels.CopyTo(p.Pixels, 0);
        else
        {
            var day = Background(view, false).Pixels;
            var night = Background(view, true).Pixels;
            for (var i = 0; i < day.Length; i++) p.Pixels[i] = Vector3.Lerp(day[i], night[i], darkness);
        }
        if (view == AcreStop.Port) Port(pen, phase, darkness, lit);
        else Khan(pen, phase, darkness, lit);
    }

    private PixelSurface Background(AcreStop view, bool night)
    {
        ref var plate = ref plates[(int)view, night ? 1 : 0];
        if (plate is not null) return plate;
        plate = new(columns, rows);
        var pen = new Sketch(plate);
        Sky(pen, night, view == AcreStop.Port);
        if (view == AcreStop.Port) Waterfront(pen, night);
        else Courtyard(pen, night);
        return plate;
    }

    // Repeated pointed arches are the visual thread through the three views.
    // A gold and lapis border travels with the aperture, then leaves the screen.
    private static void Portal(PixelSurface p, PixelSurface next, float progress)
    {
        var radius = progress * 235 - 7;
        for (var y = 0; y < p.Height; y++)
        {
            var dy = Max(0, 123 - (y + .5f) * 180 / p.Height);
            var row = p.Row(y);
            var target = next.Row(y);
            for (var x = 0; x < p.Width; x++)
            {
                var dx = Abs((x + .5f) * 320 / p.Width - 160);
                var edge = .4f * dx + Sqrt(.36f * dx * dx + dy * dy) - radius;
                if (edge < -6) row[x] = target[x];
                else if (edge < 6)
                {
                    var gold = Abs(edge) > 4 || (int)((y * 180f / p.Height - dx * .65f + 110) / 7) % 2 == 0;
                    row[x] = Rgb.Hex(gold ? 0xffcf73 : 0x0c515d).ToVector();
                }
            }
        }
    }

    private static void Sky(Sketch pen, bool night, bool sea)
    {
        var p = pen.Surface;
        var top = Rgb.Hex(night ? 0x080e36 : 0x41558a);
        var haze = Rgb.Hex(night ? 0x254982 : 0xf17467);
        var edge = Rgb.Hex(night ? 0x9381ac : 0xffd173);
        for (var y = 0; y < p.Height; y++)
        {
            var t = (float)y / p.Height * (sea ? 1.55f : 2.6f);
            var ink = t < .55f ? Rgb.Lerp(top, haze, t / .55f) : Rgb.Lerp(haze, edge, (t - .55f) / .45f);
            p.Row(y).Fill(ink.ToVector());
        }
        var a = new Plate(pen);
        var rng = new Random(1291);
        if (night)
            for (var i = 0; i < 130; i++) a.Bar(i % 4 == 0 ? 0xffebb4 : 0x769cca, rng.Next(320), rng.Next(102), 1);
        var sunX = sea ? 84 : 200;
        var sunY = sea ? 63 : 35;
        var sun = night ? 0xfff1c6 : 0xfff3ae;
        a.Glow(sun, sunX, sunY, sea ? 39 : 23, .34f);
        a.Disc(sun, sunX, sunY, sea ? night ? 15 : 25 : 12);
        if (night)
        {
            a.Disc(0xeacda7, sunX - 4, sunY + 5, 3);
            a.Disc(0xeacda7, sunX + 4, sunY - 4, 2);
        }
        for (var i = 0; i < 12; i++)
        {
            var x = i * 79 % 340 - 20;
            var y = 15 + i * 43 % 78;
            var w = 27 + i * 37 % 51;
            a.Fill(night ? 0x374d81 : 0xe58285, new(x, y), new(x + w * .23f, y - 2), new(x + w * .33f, y - 1),
                new(x + w * .56f, y - 5), new(x + w * .68f, y - 3), new(x + w, y + 1));
            a.Bar(night ? 0x786e9d : 0xffc78d, x + 4, y + 1, w * .8f);
        }
    }

    private static void Arch(Plate a, int ink, float x, float baseY, float r, float height)
    {
        var spring = baseY - height + r;
        a.Fill(ink, new(x - r, baseY), new(x - r, spring), new(x - r * .82f, spring - .51f * r),
            new(x - r * .44f, spring - .82f * r), new(x, spring - r), new(x + r * .44f, spring - .82f * r),
            new(x + r * .82f, spring - .51f * r), new(x + r, spring), new(x + r, baseY));
    }

    private static void Lamp(Plate a, float phase, bool lit, float size)
    {
        a.Fill(0x341c34, new(-6, -8), new(0, -15), new(6, -8), new(5, 6), new(0, 12), new(-5, 6));
        a.Fill(lit ? 0xffb228 : 0x377288, new(-4, -6), new(4, -6), new(4, 5), new(0, 8), new(-4, 5));
        a.Fill(lit ? 0xfff5a4 : 0x193453, new(-2, -3), new(0, -6), new(2, -3), new(2, 3), new(0, 5), new(-2, 3));
        a.Line(0xf38a31, -6, -7, 6, -7, 2);
        a.Line(0xd95b28, -5, 6, 5, 6, 1.6f);
        a.Disc(0xffc354, 0, 12, 1.4f);
        if (!lit) return;
        var shimmer = .88f + .08f * Sin(phase * 17) + .04f * Cos(phase * 41);
        a.Glow(0xff9827, 0, 0, 13 * size, .45f * shimmer);
        a.Glow(0xffeca1, 0, 0, 4 * size, .62f * shimmer);
    }

    private static void Hanging(Sketch pen, float x, float y, float size, float phase, bool lit)
    {
        var swing = 2.8f * size * Sin(phase * 3 + x);
        new Plate(pen).Line(0x25182e, x, 0, x + swing, y - 13 * size, 1.6f);
        Lamp(new Plate(pen, x + swing, y, size, -.085f * Sin(phase * 3 + x)), phase + x, lit, size);
    }

    private static void Birds(Plate a, float phase, float height, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var x = (86 + i * 13 + phase * 360 / Tau) % 360 - 20;
            var y = height + i * 7 % 16 + 4 * Sin(phase * 3 + i * .6f);
            var flap = 2.3f * Cos(phase * 26 + i);
            a.Line(0x1c2549, x - 4, y + flap - 1, x, y, 1.2f);
            a.Line(0x1c2549, x, y, x + 4, y + flap - 1, 1.2f);
        }
    }
}
