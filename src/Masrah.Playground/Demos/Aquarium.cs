namespace Masrah.Playground;

public sealed class Aquarium : Scene
{
    private static readonly string[] Fish = ["    aa   ", "a  aaaaa ", "aaawwawa#", "a  aaaaa ", "    aa   "];
    private readonly Sprite[] school = new[] { 0xff7453, 0xf6d25b, 0xef79c0, 0x5ddbf2 }.Select(ink => new Sprite(Fish,
        new Dictionary<char, Cell>
        {
            ['a'] = new(' ', default, Rgb.Hex(ink)), ['w'] = new(' ', default, Rgb.White),
            ['#'] = new('●', Rgb.Black, Rgb.Hex(ink))
        })).ToArray();

    public override void Draw(Frame f)
    {
        var t = f.Seconds;
        var c = f.Canvas;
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
        c.Text(2, 1, " BLUE LAGOON  /  SPRITES + LAYERS ", Rgb.White, CellStyle.Bold, background: f.Theme.Background);
        f.RequestNextFrame();
    }
}
