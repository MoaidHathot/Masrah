using System.Numerics;

namespace Masrah.Playground;

/// <summary>Isometric neighborhood. One turbine powers three homes. Every powered home pays rent.</summary>
public sealed class CircuitCity : Scene
{
    private const int Side = 9;
    private readonly int[] tiles = new int[Side * Side];
    private readonly List<(int Index, Vector2 Center)> terrain = [];
    private static readonly string[] Names = ["Park", "Home", "Turbine", "Tower"];
    private static readonly int[] Cost = [0, 6, 10, 14];
    private int selected = 40, tool = 1;
    private int zoom = 10;
    private double time;
    private bool paused;
    private string notice = "Click a lot to build. Reach 40 residents with adequate power.";
    public int Credits { get; private set; } = 45;
    public int Population { get; private set; } = 6;
    public int Power { get; private set; } = 3;
    private float lotRadius;
    private CellPixels pitch = new(2, 4);
    public CircuitCity()
    {
        tiles[21] = tiles[29] = tiles[48] = 1;
        tiles[19] = tiles[60] = 2;
    }
    private void Build()
    {
        if (tiles[selected] == tool) return;
        var cost = Cost[tool] - Cost[tiles[selected]] / 2;
        if (cost > Credits) { notice = "Not enough credits. Wait for rent or sell with 0."; return; }
        Credits -= cost;
        tiles[selected] = tool;
        Population = tiles.Sum(x => x == 1 ? 2 : x == 3 ? 6 : 0);
        Power = tiles.Count(x => x == 2) * 3 - Population / 2;
        notice = Power < 0 ? "Brownout! Add turbines to restore income." : Population >= 40 ? "District thriving! Goal reached." : $"{Names[tool]} placed.   Rent: {Population / 2} every 3s.";
    }
    public override void OnInput(InputEvent input)
    {
        if (input is MouseInput m)
        {
            if (m.Kind is MouseKind.WheelUp or MouseKind.WheelDown) zoom = Math.Clamp(zoom + (m.Kind == MouseKind.WheelUp ? 1 : -1), 7, 16);
            if (m.Kind != MouseKind.Press) return;
            var best = lotRadius;
            var lot = -1;
            foreach (var (i, at) in terrain)
            {
                var d = Math.Abs(at.X - (m.X + .5f) * pitch.Width) + 2 * Math.Abs(at.Y - (m.Y - 1.5f) * pitch.Height);
                if (d < best) { lot = i; best = d; }
            }
            if (lot >= 0) { selected = lot; Build(); }
        }
        if (input is not KeyInput key) return;
        switch (key.Key)
        {
            case >= ConsoleKey.D0 and <= ConsoleKey.D3: tool = key.Key - ConsoleKey.D0; break;
            case ConsoleKey.UpArrow when selected >= Side: selected -= Side; break;
            case ConsoleKey.DownArrow when selected < tiles.Length - Side: selected += Side; break;
            case ConsoleKey.LeftArrow when selected % Side > 0: selected--; break;
            case ConsoleKey.RightArrow when selected % Side < Side - 1: selected++; break;
            case ConsoleKey.Enter or ConsoleKey.Spacebar: Build(); break;
            case ConsoleKey.P: paused = !paused; break;
            default:
                if (key.Char is '+' or '=') zoom = Math.Min(16, zoom + 1);
                if (key.Char == '-') zoom = Math.Max(7, zoom - 1);
                break;
        }
    }
    public override void Draw(Frame f)
    {
        var area = f.Bounds.Row(2, f.Bounds.Height - 5);
        if (area.IsEmpty) { f.Text(f.Bounds, "CIRCUIT CITY"); return; }
        if (!paused && !f.Paused)
        {
            var previous = (int)(time / 3);
            time += f.Delta.TotalSeconds;
            if (Power >= 0) Credits += ((int)(time / 3) - previous) * Population / 2;
            f.RequestNextFrame("Turbines");
        }
        var art = f.Artwork(area, Rgb.Hex(0x081c38), still: paused);
        pitch = art.Samples;
        var surface = art.Surface;
        var pen = new Sketch(surface);
        var unit = Math.Min(surface.Width / 20f, surface.Height / 12f) * zoom / 10f;
        lotRadius = unit;
        var pan = new Vector2(selected % Side - selected / Side, (selected % Side + selected / Side - 8) * .5f) * unit * Math.Clamp((zoom - 10) / 6f, 0, 1);
        terrain.Clear();
        for (var i = 0; i < tiles.Length; i++)
        {
            var x = i % Side;
            var y = i / Side;
            var at = new Vector2(surface.Width * .5f + (x - y) * unit, surface.Height * .57f + (x + y - 8) * unit * .5f) - pan;
            terrain.Add((i, at));
            var tile = tiles[i];
            var u = new Vector2(unit * .95f, 0);
            var v = new Vector2(0, unit * .47f);
            var ground = i == selected ? Rgb.Hex(0xffdb63) : (x + y) % 2 == 0 ? Rgb.Hex(0x258b89) : Rgb.Hex(0x196074);
            pen.Polygon([at - u, at - v, at + u, at + v], ground);
            if (tile == 0) continue;
            if (tile == 2)
            {
                var hub = at - v * 3;
                pen.Line(at, hub, Rgb.White, 1.5f * art.Scale);
                for (var j = 0; j < 3; j++)
                {
                    var (s, c) = MathF.SinCos((float)time * 1.7f + j * MathF.Tau / 3 + i);
                    pen.Line(hub, hub + new Vector2(s, c) * unit * .8f, Rgb.Cyan, 1.5f * art.Scale);
                }
                continue;
            }
            var height = v * (tile == 3 ? 5 : 2);
            u *= .62f; v *= .62f;
            var roof = at - height;
            pen.Polygon([at - u, roof - u, roof + v, at + v], Rgb.Hex(0x475086));
            pen.Polygon([at + u, roof + u, roof + v, at + v], Rgb.Hex(0x9268a0));
            pen.Polygon([roof - u, roof - v, roof + u, roof + v], i == selected ? Rgb.White : Rgb.Hex(0xff998b));
            if (Power >= 0) surface.Glow(at.X + u.X * .5f, at.Y - height.Y * .35f, new(1, .79f, .34f), 1.5f * art.Scale, 1.3f);
        }
        art.Present();
        f.Text(f.Bounds, $" CIRCUIT CITY    ${Credits}    Population {Population}/40    Power {Power:+0;-0;0}", f.Theme.Primary, CellStyle.Bold);
        f.Text(f.Bounds.Row(1), $" Build {Names[tool]}   ${Cost[tool]}    Lot {selected + 1}", f.Theme.Accent);
        f.Text(f.Bounds.Row(area.Bottom), " " + notice);
        f.Text(f.Bounds.Row(area.Bottom + 1), " 1 Home $6   2 Turbine $10   3 Tower $14   0 Sell   P pause", f.Theme.Muted);
        f.Text(f.Bounds.Row(area.Bottom + 2), " Arrows move   Enter build   Wheel or +/- zoom   Turbine powers three homes", f.Theme.Muted);
    }
}
