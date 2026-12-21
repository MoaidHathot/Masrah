using System.Numerics;

namespace Masrah.Playground;

public sealed class Aquarium : Scene
{
    private static readonly string[] Fish = ["    aa   ", "a  aaaaa ", "aaawwawa#", "a  aaaaa ", "    aa   "];
    private static readonly int[] Colors = [0xff7453, 0xf6d25b, 0xef79c0, 0x5ddbf2];
    private readonly Sprite[] school = Colors.Select(ink => new Sprite(Fish,
        new Dictionary<char, Cell>
        {
            ['a'] = new(' ', default, Rgb.Hex(ink)), ['w'] = new(' ', default, Rgb.White),
            ['#'] = new('●', Rgb.Black, Rgb.Hex(ink))
        })).ToArray();
    private Vector3[] reef = [];
    private (int Width, int Height, CellPixels Pitch) reefSize;

    public override void Leave() => reef = [];

    public override void Draw(Frame f)
    {
        var t = f.Seconds;
        var c = f.Canvas;
        var art = f.Artwork(c.Bounds);
        if (art.Native) PaintWater(f, art);
        else DrawSprites(f, c, t);
        c.Text(2, 1, " BLUE LAGOON  /  SPRITES + LAYERS ", Rgb.White, CellStyle.Bold, background: f.Theme.Background);
        f.RequestNextFrame();
    }

    private void DrawSprites(Frame f, Canvas c, double t)
    {
        f.Layer("reef", water =>
        {
            for (var y = 0; y < water.Height; y++)
            for (var x = 0; x < water.Width; x++)
            {
                var sun = Math.Pow(0.5 + 0.5 * Math.Sin(x * 0.3 + y * 0.47), 5);
                var depth = (double)y / water.Height;
                var bg = Rgb.Lerp(Rgb.Hex(0x117684), Rgb.Hex(0x040d28), Math.Sqrt(depth)).Brighten((1 - depth) * sun * 0.13);
                water.Set(x, y, ' ', default, bg);
            }
        }, cached: true);
        f.Layer("bubbles", bubbles =>
        {
            for (var i = 0; i < c.Width / 2; i++)
            {
                var x = (i * 67 % c.Width) + (int)(Math.Sin(t * 1.2 + i) * 2);
                var y = c.Height - 1 - (int)((i * 73 + t * (2 + i % 4)) % c.Height);
                if (c.Visible(x, y)) bubbles.Set(x, y, i % 3 == 0 ? 'o' : '·', f.Theme.Primary, c[x, y].Background);
            }
        });
        for (var i = 0; i < Math.Max(2, c.Width / 14); i++)
        {
            var x = (int)((t * (4 + i % 5) + i * 29) % (c.Width + 12)) - 10;
            var y = (int)((i * 7) % Math.Max(1, c.Height - 7) + Math.Sin(t * 1.7 + i) + 1);
            school[i % school.Length].Draw(c, x, y, (i % 4 + 4) / 7.0);
        }
        for (var x = 0; x < c.Width; x += 3)
        for (var j = 0; j < (x * 31) % Math.Max(2, c.Height / 4) + 1; j++)
            c.Set(x + (int)(Math.Sin(x + j * 0.4 + t) * 2), c.Height - j - 1, '▌', Rgb.Hex(0x2ad6ac).Scale(0.25 + (x % 7) * 0.07));
    }

    private void PaintWater(Frame f, ArtworkLayer art)
    {
        var p = art.Surface;
        var pen = new Sketch(p);
        var (dx, dy) = art.Samples;
        var t = (float)f.Seconds;
        int w = f.Bounds.Width, h = f.Bounds.Height;
        if (reef.Length != p.Pixels.Length || reefSize != (w, h, art.Samples))
        {
            reef = new Vector3[p.Pixels.Length];
            reefSize = (w, h, art.Samples);
            for (int y = 0; y < p.Height; y++)
            {
                float depth = y / (float)p.Height;
                var baseInk = Rgb.Lerp(Rgb.Hex(0x117684), Rgb.Hex(0x040d28), MathF.Sqrt(depth)).ToVector();
                for (int x = 0; x < p.Width; x++)
                {
                    float sun = .5f + .5f * MathF.Sin(x * .3f / dx + y * .47f / dy);
                    reef[y * p.Width + x] = Vector3.Lerp(baseInk, Vector3.One, (1 - depth) * sun * sun * sun * sun * sun * .13f);
                }
            }
        }
        reef.CopyTo(p.Pixels, 0);
        for (int i = 0; i < w / 2; i++)
        {
            float x = (i * 67 % w + MathF.Sin(t * 1.2f + i) * 2) * dx;
            float y = (h - (i * 73 + t * (2 + i % 4)) % h) * dy;
            pen.Ring(x, y, dx * (i % 3 == 0 ? .54f : .24f), Math.Max(1, dx * .1f), f.Theme.Primary.ToVector(), .72f);
        }
        for (int i = 0; i < Math.Max(2, w / 14); i++)
        {
            float x = ((t * (4 + i % 5) + i * 29) % (w + 12) - 5) * dx;
            float y = (i * 7 % Math.Max(1, h - 7) + MathF.Sin(t * 1.7f + i) + 3) * dy;
            var ink = Rgb.Hex(Colors[i % Colors.Length]);
            float tail = MathF.Sin(t * 6 + i) * .55f * dy;
            pen.Polygon([new(x - dx, y), new(x - 4 * dx, y - 1.4f * dy + tail), new(x - 4 * dx, y + 1.4f * dy + tail)], ink);
            pen.Ellipse(x, y, 2.9f * dx, 1.4f * dy, ink.ToVector());
            pen.Ellipse(x, y + .65f * dy, 1.6f * dx, dy * .4f, Vector3.One, .72f);
            pen.Circle(x + 1.6f * dx, y - .32f * dy, .55f * dx, Vector3.One);
            pen.Circle(x + 1.7f * dx, y - .32f * dy, .32f * dx, Vector3.Zero);
        }
        for (int x = 0; x < w; x += 3)
        {
            var green = Rgb.Hex(0x2ad6ac).Scale(.25 + x % 7 * .07);
            var root = new Vector2(x * dx, h * dy);
            for (int j = 1; j <= x * 31 % Math.Max(2, h / 4) + 1; j++)
            {
                var next = new Vector2((x + MathF.Sin(x + j * .4f + t) * 2) * dx, (h - j) * dy);
                pen.Line(root, next, green, dx * .62f);
                root = next;
            }
        }
        art.Present();
    }
}
