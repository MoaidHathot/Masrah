using System.Numerics;

namespace Masrah.Examples;

/// <summary>Midnight Express: an original pixel painting of Seattle after dark.</summary>
public sealed class City : Scene
{
    private Vector3[] skyline = [];
    private (int W, int H, Rgb Primary, int Daylight) cache;
    private readonly List<(int X, int Y, Rgb Color)> lights = [];
    private bool rain;
    private bool daylight;
    private double sunrise;
    private double start;
    private double direction;
    private readonly bool film;
    private static readonly Rgb Gold = Rgb.Hex(0xffc67c);
    private static readonly Rgb Pearl = Rgb.Hex(0xfff4d6);
    private static readonly Rgb Ink = Rgb.Hex(0x090e27);

    public City() { }
    public City(bool film) => this.film = film;

    public override void Leave()
    {
        skyline = [];
        lights.Clear();
        cache = default;
    }

    public override void OnKey(KeyInput key)
    {
        if (Stage.Quality.Handle(key, plusMinus: false)) return;
        switch (key.Char)
        {
            case '+' or '=': Stage.Speed = Math.Min(4, Stage.Speed * 1.25); break;
            case '-' or '_': Stage.Speed = Math.Max(0.25, Stage.Speed / 1.25); break;
        }
        switch (key.Key)
        {
            case ConsoleKey.Spacebar: Stage.Paused = !Stage.Paused; break;
            case ConsoleKey.N:
                daylight = !daylight;
                direction = daylight ? 1 : -1;
                if (Stage.Paused) sunrise = daylight ? 1 : 0;
                break;
            case ConsoleKey.R: rain = !rain; break;
            case ConsoleKey.T: Stage.NextTheme(); break;
            case ConsoleKey.Q: Stage.Quit(); break;
        }
    }

    public override void Draw(Frame f)
    {
        var c = f.Canvas;
        var w = c.Width;
        var rows = c.Height - (film ? 0 : 2);
        if (w < 32 || rows < 10)
        {
            c.Text(0, 0, "Midnight Express / 32x12", f.Theme.Primary);
            return;
        }
        var time = f.Seconds;
        if (film)
        {
            var script = f.Elapsed.TotalSeconds % 20;
            f.Diagnostics.XRay = script is >= 6 and < 14;
            time = script - Math.Clamp(script - 10, 0, 2);
        }
        sunrise = Math.Clamp(sunrise + direction * (time - start) / 3, 0, 1);
        start = time;
        var artwork = f.Artwork(new(0, 0, w, rows), Ink);
        var p = new Paint(artwork.Surface, artwork.Samples);
        // City lights, streets and architecture are deterministic. Only rebuild
        // the matte when the palette, the sun or the viewport changes.
        var day = (int)Math.Round(Easing.Smooth(sunrise) * 48);
        var key = (p.W, p.H, f.Theme.Primary, day);
        if (cache != key)
        {
            Skyline(p, f.Theme, day / 48f);
            if (skyline.Length != p.Pixels.Length) skyline = new Vector3[p.Pixels.Length];
            p.Pixels.CopyTo(skyline, 0);
            cache = key;
        }
        else skyline.CopyTo(p.Pixels, 0);

        NightLights(p, time, day / 48f);
        Train(p, time, f.Theme.Primary);
        Water(p, time, day / 48f);
        Ferry(p, time);
        if (rain) Rain(p, time);
        artwork.Present();
        if (!film)
        {
            var label = w >= 68 ? " M I D N I G H T   E X P R E S S " : " MIDNIGHT EXPRESS ";
            c.Text(2, 1, label, Pearl, CellStyle.Bold, background: Ink);
            if (w >= 68) c.Text(2, 2, " SEATTLE   /   ELLIOTT BAY ", f.Theme.Primary, background: Ink);
            var hint = w >= 101 ? "X x-ray   F stats   R rain   N sunrise   T palette   +/- speed   Space pause   Q quit"
                : w >= 65 ? "X x-ray  R rain  N sunrise  Space pause  Q quit" : "X x-ray  Space pause  Q quit";
            c.Fill(0, rows, w, 2, Ink);
            c.HorizontalLine(0, rows, w, f.Theme.Primary.Scale(0.28));
            if (w >= 60) c.Text(2, rows, $" {f.Quality.Label()}  H HD  A auto ", f.Theme.Primary);
            c.Text(2, rows + 1, hint, f.Theme.Text);
            var mode = f.Paused ? " PAUSED " : rain ? " RAIN " : daylight ? " DAWN " : " NIGHT ";
            if (w > hint.Length + 13) c.Text(w - mode.Length - 2, rows + 1, mode, Ink, CellStyle.Bold, background: f.Theme.Primary);
        }
        f.RequestNextFrame();
    }

    private void Skyline(Paint p, Theme theme, float day)
    {
        lights.Clear();
        var rng = new Random(1701);
        var upper = Rgb.Lerp(Rgb.Hex(0x080d2a), Rgb.Hex(0x3577ac), day);
        var middle = Rgb.Lerp(Rgb.Hex(0x393270), Rgb.Hex(0xf88791), day);
        var horizon = Rgb.Lerp(theme.Accent, Gold, 0.38 + day * 0.5);
        for (var y = 0; y < p.Shore; y++)
        {
            var v = y / (double)p.Shore;
            var sky = v < 0.53 ? Rgb.Lerp(upper, middle, v / 0.53) : Rgb.Lerp(middle, horizon, (v - 0.53) / 0.47);
            p.Bar(0, y, p.W, 1, sky);
        }
        for (var i = 0; i < (int)(p.W / p.ScaleX) * (int)(p.Shore / p.ScaleY) / 150; i++)
        {
            var x = rng.Next(p.W);
            var y = rng.Next(Math.Max(1, p.Shore * 2 / 3));
            p.Dot(x, y, Rgb.Lerp(p.Get(x, y), Pearl, rng.NextDouble() * 0.86 * (1 - day)));
        }
        var moonX = p.W * 78 / 100;
        var moonY = p.Shore * 25 / 100;
        var r = Math.Max(3, Math.Min(p.H / 10, p.W / 11));
        p.Glow(moonX, moonY, Rgb.Lerp(Pearl, Gold, day), 2.3f * r, 0.24f);
        var moon = Rgb.Lerp(Pearl, Rgb.Hex(0xffdd87), day);
        for (var j = -r; j <= r; j++)
        for (var i = -r; i <= r; i++)
        {
            var distance = (i * i + j * j) / (double)(r * r);
            if (distance > 1) continue;
            var crater = (i + r / 3) * (i + r / 3) + (j - r / 5) * (j - r / 5) < r * r / 15 ||
                (i - r / 3) * (i - r / 3) + (j + r / 2) * (j + r / 2) < r * r / 22;
            p.Dot(moonX + i, moonY + j, moon.Scale(1 - (0.10 * distance + (crater ? 0.11 : 0)) * (1 - day)));
        }

        // A snow-covered volcanic ridge above the city, with a second dark foothill layer.
        for (var x = 0; x < p.W; x++)
        {
            var u = x / (double)p.W;
            var ridge = Math.Abs(u - 0.55) * 1.65;
            var top = (int)(p.Shore * (0.35 + Math.Min(0.4, ridge) + Math.Sin(u * 61) * 0.015 + Math.Sin(u * 169) * 0.009));
            var snow = Math.Max(0, (int)((0.16 - ridge * 0.5 + Math.Sin(u * 178) * 0.05) * p.Shore));
            p.Bar(x, top, 1, p.Shore - top, Rgb.Lerp(Rgb.Hex(0x514278), Rgb.Hex(0x925e91), day));
            p.Bar(x, top, 1, snow, Rgb.Lerp(u < 0.55 ? Rgb.Hex(0xd8a8d5) : Rgb.Hex(0x9285bf), Pearl, day * 0.65));
            var dark = (int)(p.Shore * (0.64 + 0.045 * Math.Sin(u * 33) + 0.025 * Math.Sin(u * 90)));
            p.Bar(x, dark, 1, p.Shore - dark, Rgb.Hex(0x353063));
        }
        for (var layer = 0; layer < 2; layer++)
        for (var x = -p.X(4); x < p.W;)
        {
            var width = p.X(rng.Next(6, 15) + 4 * layer);
            var u = x / (double)p.W;
            var high = (u is < 0.39 or > 0.69) ? 0.58 : 0.31;
            var top = (int)(p.Shore * (1 - (0.17 + rng.NextDouble() * (high - 0.17)) * (1 - layer * 0.33)));
            var body = Rgb.Lerp(layer == 0 ? Rgb.Hex(0x292858) : Ink, theme.Secondary, rng.NextDouble() * 0.10 + day * 0.14);
            p.Bar(x, top, width, p.Shore - top, body);
            p.Bar(x + p.X(1), top - p.Y(2), width / 2, p.Y(2), body);
            p.Bar(x, top, 1, p.Shore - top, Rgb.Lerp(body, theme.Accent, 0.25));
            if (rng.Next(5) == 0) p.Bar(x + p.X(3), top - p.Y(6), 1, p.Y(5), body);
            for (var wy = top + p.Y(3); wy < p.Rail - p.Y(2); wy += p.Y(4))
            for (var wx = x + p.X(2); wx < x + width - p.X(1); wx += p.X(3))
            {
                var on = rng.NextDouble() < 0.46;
                var lamp = rng.Next(3) == 0 ? theme.Primary : Gold;
                var window = Rgb.Lerp(body, lamp, on ? (0.75 - day * 0.46) : 0.09);
                p.Bar(wx, wy, p.X(1), p.Y(2), window);
                if (rng.Next(10) == 0) lights.Add((wx, wy, lamp));
            }
            x += width + p.X(rng.Next(0, 3));
        }
        Needle(p, theme);
        // Steel trestles, piers, rails and amber service lights.
        p.Bar(0, p.Rail, p.W, p.Shore - p.Rail, Ink);
        p.Bar(0, p.Rail, p.W, 1, Rgb.Hex(0x9298bc));
        p.Bar(0, p.Rail + 2, p.W, 1, Rgb.Hex(0x303964));
        for (var x = 0; x < p.W; x += p.X(18))
        {
            p.Bar(x, p.Rail + 3, p.X(2), p.Shore - p.Rail - 3, Rgb.Hex(0x25355a));
            if (p.ScaleX > 1) p.Glow(x + p.X(9), p.Rail + 2, Gold, p.ScaleX, .25f);
            p.Dot(x + p.X(9), p.Rail + 2, Gold);
        }
    }

    private static void Needle(Paint p, Theme theme)
    {
        var x = p.W / 5;
        var deck = p.Shore * 32 / 100;
        var radius = Math.Clamp(p.Shore / 8, 5, Math.Max(6, p.W / 10));
        for (var y = deck; y < p.Rail; y++)
        {
            var u = (double)(y - deck) / (p.Rail - deck);
            var s = (int)(radius * (0.13 + 1.2 * Math.Pow(u - 0.38, 2)));
            p.Bar(x - s - p.X(1), y, p.X(2), 1, Rgb.Hex(0x080c21));
            p.Dot(x - s - p.X(1) - 1, y, Rgb.Hex(0xff9f81));
            p.Bar(x + s, y, p.X(2), 1, Ink);
            p.Dot(x + s + p.X(2) - 1, y, theme.Primary.Scale(0.8));
            p.Bar(x, y, p.X(1), 1, Rgb.Hex(0x242944));
        }
        p.Bar(x, deck - radius - p.Y(6), 1, radius + p.Y(6), Pearl);
        p.Bar(x - p.X(1), deck - p.Y(8), p.X(3), p.Y(8), theme.Primary.Scale(0.75));
        for (var i = -radius; i <= radius; i++)
        {
            var v = Math.Abs(i) / (double)radius;
            var roof = deck - p.Y(2) - (int)(p.Y(4) * (1 - v) * (1 - v));
            p.Bar(x + i, roof, 1, deck - roof + (int)(p.Y(4) * (1 - v)), Ink);
            p.Dot(x + i, roof, Pearl);
            if (v < 0.93) p.Bar(x + i, deck - p.Y(2), 1, p.Y(2), i % p.X(3) == 0 ? Ink : Gold);
            p.Dot(x + i, deck, theme.Primary);
            if (v < 0.62) p.Dot(x + i, deck + p.Y(3), theme.Accent);
        }
    }

    private void NightLights(Paint p, double t, float day)
    {
        var beacon = (float)(0.5 + 0.5 * Math.Cos(t * 5));
        p.Glow(p.W / 5, p.Shore * 32 / 100 - Math.Clamp(p.Shore / 8, 5, Math.Max(6, p.W / 10)) - p.Y(6), Rgb.Hex(0xff3555), 2.4f * p.ScaleX, beacon);
        foreach (var light in lights)
            if (Math.Sin(t * 0.7 + light.X * 43 + light.Y * 7) > 0.96)
                p.Bar(light.X, light.Y, p.X(1), p.Y(1), light.Color.Scale(0.9 - day * 0.5));
        for (var i = 0; i < 12; i++)
        {
            var twinkle = Math.Max(0, Math.Sin(t * 1.9 + 17 * i));
            p.Glow((i * 97 + 33) % p.W, (i * 37 + 8) % (p.Shore / 3), Pearl, 1.5f, (float)(twinkle * twinkle) * (1 - day));
        }
        var comet = t % 8;
        if (comet > 2) return;
        for (var i = 0; i < 14; i++)
        {
            var x = p.W * 0.34 + comet * p.W * 0.17 - i;
            p.Glow((float)x, (float)(p.H * 0.04 + comet * p.H * 0.073 - i * 0.3), Pearl, 0.9f,
                (float)(Math.Sin(comet * Math.PI / 2) * (1 - i / 14.0)) * (1 - day));
        }
    }

    private static void Train(Paint p, double time, Rgb accent)
    {
        // Dimensions and speed are defined on the original drawing sheet.
        // Only the raster grid changes when the viewer adjusts quality.
        var car = p.X(Math.Clamp((int)(p.W / p.ScaleX) / 7, 19, 46));
        var length = car * 4;
        var period = p.W + length + p.X(32);
        var front = p.W + p.X(10) - (int)((time * (p.W + length) / 8 + p.W * 0.71) % period);
        var h = p.Y(Math.Clamp((int)(p.H / p.ScaleY) / 10, 8, 16));
        var roof = p.Rail - h;
        // The nose catches the track lights; the headlamp throws a tapered beam.
        for (var i = 1; i <= p.X(26); i++)
        for (var dy = -i / 6; dy <= i / 6; dy++)
        {
            var x = front - i;
            var y = p.Rail - p.Y(4) + dy;
            p.Dot(x, y, Rgb.Lerp(p.Get(x, y), Pearl, (27 - i / p.ScaleX) / 65.0));
        }
        var body = Rgb.Hex(0xdbebfa);
        for (var i = 0; i < length; i++)
        {
            var x = front + i;
            var col = i % car;
            var inset = Math.Max(0, p.Y(5) - Math.Min(i, length - 1 - i));
            var split = col >= car - p.X(2) && i < length - p.X(2);
            p.Bar(x, roof + inset, 1, h - inset, split ? Ink : body);
            p.Bar(x, p.Rail - p.Y(2), 1, p.Y(2), Rgb.Hex(0x283354));
            if (split) continue;
            p.Dot(x, roof + inset, Rgb.Hex(0x6681ac));
            p.Bar(x, p.Rail - p.Y(4), 1, p.Y(2), accent);
            var window = col >= p.X(2) && col < car - p.X(4) && col % p.X(6) >= p.X(2);
            var ink = window ? (i % p.X(17) > p.X(10) ? Pearl : Gold) : Rgb.Hex(0x112341);
            if (i < p.X(6) || i >= length - p.X(6)) ink = Rgb.Hex(0x174061);
            p.Bar(x, roof + p.Y(2) + inset, 1, h - p.Y(6) - inset, ink);
            if (window && h >= p.Y(12) && i % p.X(7) == p.X(4))
                p.Bar(x, p.Rail - p.Y(7), p.X(1), p.Y(3), Rgb.Hex(0x6b4443));
            if (col == p.X(1) || col == car - p.X(4)) p.Dot(x, p.Rail - 1, Ink);
        }
        p.Glow(front, p.Rail - p.Y(4), Pearl, 3.6f * p.ScaleX, 0.76f);
        p.Glow(front + length, p.Rail - p.Y(4), Rgb.Hex(0xff2436), 2.1f * p.ScaleX, 0.9f);
    }

    private static void Water(Paint p, double time, float day)
    {
        var deep = Rgb.Lerp(Rgb.Hex(0x050d26), Rgb.Hex(0x3f3866), day);
        for (var y = p.Shore; y < p.H; y++)
        {
            var k = y - p.Shore;
            var offset = k % 3 == 0 ? (int)(Math.Sin(time * 1.3 + y) * 2.5) : 0;
            var line = k % 4 == 0;
            for (var x = 0; x < p.W; x++)
            {
                var mirrored = p.Get(x + offset, p.Shore - 1 - k);
                var shade = line ? 0.85 : 0.43 + 0.4 * k / (p.H - p.Shore);
                var color = Rgb.Lerp(mirrored, deep, shade);
                if ((x + y * 9) % 13 < 5 && y % 2 == 0) color = Rgb.Lerp(color, deep, 0.6);
                p.Dot(x, y, color);
            }
        }
        for (var i = 0; i < p.H / 2; i++)
        {
            var x = p.W * 78 / 100 + (i * i * 7 % 41) - 20;
            var y = p.Shore + i * 13 % (p.H - p.Shore);
            var glow = 0.2 + 0.25 * Math.Sin(time * 2 + i * 4);
            if (glow > 0) p.Bar(x, y, i % 4 + 1, 1, Rgb.Lerp(p.Get(x, y), Pearl, glow));
        }
    }

    private static void Ferry(Paint p, double time)
    {
        var x = (int)((time * 5 * p.ScaleX + p.W * 0.17) % (p.W + p.X(40))) - p.X(12);
        var y = p.Shore + (p.H - p.Shore) * 3 / 5;
        p.Bar(x, y, p.X(24), p.Y(2), Rgb.Hex(0x1e566b));
        p.Bar(x + p.X(2), y - p.Y(3), p.X(19), p.Y(3), Pearl);
        p.Bar(x + p.X(6), y - p.Y(5), p.X(10), p.Y(2), Rgb.Hex(0x9ab7c5));
        p.Bar(x + p.X(10), y - p.Y(8), 1, p.Y(4), Rgb.White);
        for (var i = 3; i < 21; i += 3) p.Bar(x + p.X(i), y - p.Y(2), p.X(2), p.Y(1), Ink);
        p.Glow(x + p.X(23), y, Gold, 2f * p.ScaleX, 0.8f);
        for (var i = 0; i < 14; i += 3) p.Dot(x - p.X(i), y + p.Y(1), Rgb.Hex(0x80aaba).Scale(1 - i / 15.0));
    }

    private static void Rain(Paint p, double time)
    {
        for (var i = 0; i < p.W / 2; i++)
        {
            var y = (int)((i * 391 + time * (92 + 8 * (i % 4))) * p.ScaleY % p.H);
            var x = (i * 59 + p.W - y / 4) % p.W;
            for (var k = 0; k < p.Y(5); k++) p.Dot(x + k / 3, y - k, Rgb.Lerp(p.Get(x, y), Rgb.Hex(0xb7d9fe), 0.28 - k * 0.04 / p.ScaleY));
        }
    }

    private readonly struct Paint(PixelSurface surface, CellPixels samples)
    {
        public float ScaleX => samples.Width * .5f;
        public float ScaleY => samples.Height * .25f;
        public int X(int value) => (int)MathF.Round(value * ScaleX);
        public int Y(int value) => (int)MathF.Round(value * ScaleY);
        public Vector3[] Pixels => surface.Pixels;
        public int W => surface.Width;
        public int H => surface.Height;
        public int Shore => H * 76 / 100;
        public int Rail => Shore - Math.Max(4, H / 24);
        public void Dot(int x, int y, Rgb color) => surface.SetPixel(x, y, color);
        public Rgb Get(int x, int y) => (uint)x < W && (uint)y < H ? Rgb.FromVector(Pixels[y * W + x]) : Ink;
        public void Glow(float x, float y, Rgb color, float radius, float amount) => surface.Glow(x, y, color.ToVector(), radius, amount);
        public void Bar(int x, int y, int width, int height, Rgb color)
        {
            var left = Math.Max(0, x);
            var right = Math.Min(W, x + width);
            if (right <= left) return;
            for (var row = Math.Max(0, y); row < Math.Min(H, y + height); row++)
                surface.Row(row)[left..right].Fill(color.ToVector());
        }
    }
}
