namespace Masrah.Playground;

// Generated RGB24 art keeps the gallery offline. The same API takes decoded photos.
public sealed class Images : Scene
{
    private readonly Lazy<RgbImage[]> prints = new(() => [Paint(0), Paint(1), Paint(2)]);
    private int selected;
    public override void OnKey(KeyInput key)
    {
        if (key.Key == ConsoleKey.RightArrow) selected = (selected + 1) % 3;
        if (key.Key == ConsoleKey.LeftArrow) selected = (selected + 2) % 3;
    }

    public override void Draw(Frame f)
    {
        var paper = Rgb.Hex(0x111528);
        var body = f.Panel(f.Bounds.Center(112, 32), " TRAVEL JOURNAL ");
        f.Text(body.Row(1), "Three views of the Pacific Northwest", f.Theme.Primary, CellStyle.Bold);
        var columns = body.Row(3, body.Height - 6).Columns(Track.Fill(), Track.Fill(), Track.Fill());
        string[] locations = ["Olympic", "Baker", "Rainier"];
        for (var i = 0; i < columns.Length; i++)
        {
            var box = columns[i];
            var inner = f.Panel(box, locations[(i + selected) % 3]);
            f.Image(inner, prints.Value[(i + selected) % 3], ImageFit.Cover, 1.5f, paper);
        }
        var mode = f.Canvas.NativeImages ? "SIXEL" : "BLOCKS";
        f.Text(body.Row(body.Height - 2), $"{mode}   /   Left and Right rotate the prints", f.Theme.Muted);
    }

    private static RgbImage Paint(int index)
    {
        var data = new byte[320 * 400 * 3];
        var top = new[] { Rgb.Hex(0x163463), Rgb.Hex(0x3b1f6f), Rgb.Hex(0x082f45) }[index];
        var horizon = new[] { Rgb.Hex(0xff985c), Rgb.Hex(0xf774ac), Rgb.Hex(0x55f2d4) }[index];
        for (var y = 0; y < 400; y++)
        for (var x = 0; x < 320; x++)
        {
            var u = x / 320.0;
            var v = y / 400.0;
            var sky = Rgb.Lerp(top, horizon, v * 1.5);
            var sun = Math.Pow((u - 0.33 - 0.16 * index) * 0.8, 2) + Math.Pow(v - 0.34, 2);
            if (sun < 0.015) sky = Rgb.Hex(0xffeac4);
            for (var band = 0; band < 6; band++)
            {
                var ridge = 0.45 + band * 0.085 + Math.Sin(u * 10 + index + band * 5) * 0.07 + Math.Sin(u * 24 + band) * 0.024;
                if (v > ridge) sky = Rgb.Lerp(horizon, top, 0.25 + 0.15 * band).Scale(1 - band * 0.11);
            }
            var offset = (y * 320 + x) * 3;
            data[offset] = sky.R; data[offset + 1] = sky.G; data[offset + 2] = sky.B;
        }
        return new(320, 400, data);
    }
}
