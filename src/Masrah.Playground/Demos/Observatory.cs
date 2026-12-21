using System.Numerics;

namespace Masrah.Playground;

public sealed class Observatory : Scene
{
    private readonly record struct Star(Vector2 At, Rgb Color, float Luminosity);
    private readonly List<Star> stars = [];
    private readonly Dictionary<(int, int), List<int>> sectors = [];
    private readonly Camera2D camera = new();
    private int selected;
    public int Selected => selected;
    public float Zoom => camera.Zoom;
    public override void Enter()
    {
        if (stars.Count > 0) return;
        var rng = new Random(72);
        for (var i = 0; i < 5000; i++)
        {
            var r = 420 * MathF.Sqrt(rng.NextSingle());
            var a = r * .016f + (i % 3) * MathF.Tau / 3 + (rng.NextSingle() - .5f) * .48f;
            var p = i == 0 ? Vector2.Zero : new Vector2(r * MathF.Cos(a), .58f * r * MathF.Sin(a)) + new Vector2(rng.NextSingle(), rng.NextSingle()) * 12;
            var key = Bucket(p);
            if (!sectors.TryGetValue(key, out var list)) sectors[key] = list = [];
            list.Add(i);
            stars.Add(new(p, Rgb.Lerp(Rgb.Hex(0x70aaff), Rgb.Hex(0xffd491), rng.NextDouble()), .2f + .8f * rng.NextSingle()));
        }
    }
    private static (int X, int Y) Bucket(Vector2 p) => ((int)MathF.Floor(p.X / 32), (int)MathF.Floor(p.Y / 32));
    public override void OnKey(KeyInput key)
    {
        var amount = 30 / camera.Zoom;
        switch (key.Key)
        {
            case ConsoleKey.LeftArrow: camera.Pan(-amount, 0); break;
            case ConsoleKey.RightArrow: camera.Pan(amount, 0); break;
            case ConsoleKey.UpArrow: camera.Pan(0, -amount); break;
            case ConsoleKey.DownArrow: camera.Pan(0, amount); break;
            case ConsoleKey.Enter or ConsoleKey.Home: camera.Position = stars[selected].At; break;
            case ConsoleKey.N: selected = (selected + 1) % stars.Count; camera.Position = stars[selected].At; break;
            case ConsoleKey.R: camera.Position = default; camera.Zoom = 1; selected = 0; break;
            default:
                if (key.Char is '+' or '=') camera.Zoom = Math.Min(48, camera.Zoom * 1.4f);
                if (key.Char == '-') camera.Zoom = Math.Max(.75f, camera.Zoom / 1.4f);
                break;
        }
    }
    public override void Draw(Frame f)
    {
        var area = f.Bounds.Row(2, f.Bounds.Height - 4);
        if (area.IsEmpty) { f.Text(f.Bounds, "OBSERVATORY"); return; }
        var art = f.Artwork(area, Rgb.Hex(0x030719), still: true);
        var surface = art.Surface;
        var world = new Drawing2D(art);
        world.ViewBox(0, 0, 900, 550, camera: camera);
        Vector2? pick = null;
        foreach (var input in f.Input.Events)
        {
            if (input is MouseInput m && area.Contains(m.X, m.Y))
            {
                var p = world.FromCell(m.X, m.Y - area.Y);
                if (m.Kind == MouseKind.Press) pick = p;
                if (m.Kind is MouseKind.WheelDown or MouseKind.WheelUp)
                {
                    var zoom = Math.Clamp(camera.Zoom * (m.Kind == MouseKind.WheelUp ? 1.4f : 1 / 1.4f), .75f, 48);
                    camera.ZoomAt(p, zoom / camera.Zoom);
                    world.ViewBox(0, 0, 900, 550, camera: camera);
                }
            }
        }
        var min = Bucket(world.ToWorld(default));
        var max = Bucket(world.ToWorld(new(surface.Width, surface.Height)));
        var nearest = float.MaxValue;
        var center = world.ToPixel(default);
        surface.Glow(center.X, center.Y, new(.52f, .21f, .43f), Math.Min(80 * art.Scale, surface.Height * .2f * camera.Zoom), .88f);
        for (var y = Math.Max(-10, min.Y); y <= Math.Min(10, max.Y); y++)
            for (var x = Math.Max(-15, min.X); x <= Math.Min(15, max.X); x++)
            {
                if (!sectors.TryGetValue((x, y), out var entries)) continue;
                foreach (var i in entries)
                {
                    var star = stars[i];
                    var p = world.ToPixel(star.At);
                    if (p.X < 0 || p.Y < 0 || p.X >= surface.Width || p.Y >= surface.Height) continue;
                    if (pick is { } at && Vector2.DistanceSquared(star.At, at) is var d && d < nearest) { nearest = d; selected = i; }
                    var color = star.Color.ToVector() * star.Luminosity;
                    surface.Add((int)p.X, (int)p.Y, color);
                    if (star.Luminosity > .9f || camera.Zoom > 5) surface.Glow(p.X, p.Y, color, art.Scale * Math.Min(6, .9f + camera.Zoom * .18f), .65f);
                    else if (art.Scale > 1) surface.Glow(p.X, p.Y, color, art.Scale * .45f, .6f);
                }
            }
        var choice = stars[selected];
        var position = world.ToPixel(choice.At);
        new Sketch(surface).Ring(position.X, position.Y, 6 * art.Scale, 1.5f * art.Scale, f.Theme.Primary.ToVector());
        art.Present();
        f.Text(f.Bounds, $" OBSERVATORY   /   SPIRAL 72     5,000 stars    {camera.Zoom:F1}x", f.Theme.Primary, CellStyle.Bold);
        f.Text(f.Bounds.Row(1), $" M-{selected:D4}   luminosity {choice.Luminosity:F2}", f.Theme.Accent);
        f.Text(f.Bounds.Row(area.Bottom), $" Galactic coordinates   {choice.At.X:F2}, {choice.At.Y:F2}   /   sector {Bucket(choice.At)}");
        f.Text(f.Bounds.Row(area.Bottom + 1), " Click select   Wheel or +/- zoom   Arrows pan   Enter center   N next   R home", f.Theme.Muted);
    }
}
