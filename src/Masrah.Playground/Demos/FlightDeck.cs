using System.Numerics;
using Masrah.ThreeD;

namespace Masrah.Playground;

/// <summary>Follow a three-gate course through a tessellated mountain valley.</summary>
public sealed class FlightDeck : Scene
{
    private readonly World3D world = new() { Ambient = new(.35f, .4f, .57f) };
    private float travel, lateral, bank, climb;
    public float Altitude { get; private set; } = 5;
    public int Score { get; private set; }
    public int Speed { get; private set; } = 65;
    private int next;
    private bool hold;
    private string status = "Fly through the gold gates";
    private static Vector3 Gate(int index) => new(index switch { 0 => 0, 1 => 3, _ => -3 }, 5 + index * .75f, -18 - index * 22);
    public override void Enter()
    {
        if (world.Objects.Count != 0) return;
        world.Add(Light.Directional(.6f, -1, -.5f, .85f, Rgb.Hex(0xffbd84)));
        world.Camera.Far = 125;
        world.Camera.FieldOfView = 1.25f;
        world.Add(Mesh.Parametric(36, 64, (u, v) =>
        {
            var x = 58 * u - 29;
            var z = 5 - 135 * v;
            var lift = Math.Max(0, Math.Abs(x) - 5) * .7f;
            var peaks = .86f + .28f * MathF.Sin(z * .4f + x) + .25f * MathF.Cos(z * .75f - x * .5f);
            return new(x, lift * peaks + .24f * MathF.Cos(x + z), z);
        }).Material(new(Rgb.Hex(0x6171ab))));
        for (var i = 0; i < 3; i++)
        {
            var ring = Mesh.Parametric(32, 4, (u, v) =>
            {
                var (s, c) = MathF.SinCos(MathF.Tau * u);
                var r = 2.2f + .16f * MathF.Cos(MathF.Tau * v);
                return new(c * r, s * r, .16f * MathF.Sin(MathF.Tau * v));
            }).Material(new(Rgb.Hex(0xffbf40)));
            ring.Transform = Matrix4x4.CreateTranslation(Gate(i));
            world.Add(ring);
        }
        for (var i = 0; i < 32; i++)
        {
            var light = Mesh.Cube(.3f).Material(new(Rgb.Cyan));
            light.Transform = Matrix4x4.CreateTranslation((i % 2 == 0 ? 1 : -1) * 5, .6f, -i / 2 * 5);
            world.Add(light);
        }
    }
    public override void OnKey(KeyInput k)
    {
        switch (k.Key)
        {
            case ConsoleKey.LeftArrow: bank = Math.Max(-1, bank - .2f); break;
            case ConsoleKey.RightArrow: bank = Math.Min(1, bank + .2f); break;
            case ConsoleKey.UpArrow: climb = Math.Min(1, climb + .2f); break;
            case ConsoleKey.DownArrow: climb = Math.Max(-1, climb - .2f); break;
            case ConsoleKey.W: Speed = Math.Min(150, Speed + 10); break;
            case ConsoleKey.S: Speed = Math.Max(15, Speed - 10); break;
            case ConsoleKey.P: hold = !hold; break;
            case ConsoleKey.V: world.Wireframe = !world.Wireframe; break;
            case ConsoleKey.R: lateral = bank = climb = travel = 0; Altitude = 5; next = Score = 0; break;
        }
    }
    public override void Draw(Frame f)
    {
        if (f.Bounds.Width < 30 || f.Bounds.Height < 10) { f.Text(f.Bounds, "FLIGHT DECK"); return; }
        var dt = hold ? 0 : (float)Math.Min(.2, f.Delta.TotalSeconds);
        travel += Speed * .1f * dt;
        lateral = Math.Clamp(lateral + bank * 6 * dt, -7, 7);
        Altitude = Math.Clamp(Altitude + climb * 4 * dt, 1.4f, 10);
        bank *= MathF.Exp(-dt * 1.8f);
        climb *= MathF.Exp(-dt * 1.8f);
        if (next < 3 && travel >= -Gate(next).Z)
        {
            var success = Vector2.Distance(new(lateral, Altitude), new(Gate(next).X, Gate(next).Y)) < 2.05f;
            if (success) Score++;
            status = success ? "Gate cleared" : "Gate missed";
            next++;
        }
        if (travel >= 70) { travel = 0; next = 0; }
        var camera = world.Camera;
        camera.Position = new(lateral, Altitude, -travel);
        camera.Target = camera.Position + new Vector3(bank * .14f, -.12f + .18f * climb, -1);
        camera.Up = new(MathF.Sin(bank * .42f), MathF.Cos(bank * .42f), 0);
        var body = f.Bounds.Row(2, f.Bounds.Height - 4);
        var surface = f.Surface(body.Width, body.Height);
        for (var y = 0; y < surface.Height; y++) surface.Row(y).Fill(Vector3.Lerp(new(.04f, .07f, .29f), new(1, .52f, .35f), Math.Min(1, 1.9f * y / surface.Height)));
        surface.Glow(surface.Width * .66f, surface.Height * .31f, new(1, .78f, .29f), surface.Height * .13f, 1.2f);
        world.Draw(surface);
        surface.Present(f.Canvas, body.X, body.Y, f.Theme.Background);
        var center = body.Center(13, 1);
        f.Text(center, "---[  +  ]---", Rgb.White, CellStyle.Bold);
        f.Text(f.Bounds, $" FLIGHT DECK   /   ALPINE RUN     {Speed} KT    ALT {Altitude * 100:0000}    SCORE {Score}", f.Theme.Primary);
        f.Text(f.Bounds.Row(1), $" {status}    {(hold ? "HOLD" : "LIVE")}", f.Theme.Accent);
        if (next < 3) f.Text(f.Bounds.Row(body.Bottom), $" Gate {next + 1}: lateral {Gate(next).X - lateral:+0.0;-0.0;0}    climb {Gate(next).Y - Altitude:+0.0;-0.0;0}    range {-Gate(next).Z - travel:00.0}");
        f.Text(f.Bounds.Row(body.Bottom + 1), " Arrows steer   W/S throttle   V wireframe   P hold   R restart", f.Theme.Muted);
        if (!hold && !f.Paused) f.RequestNextFrame("Flight");
    }
}
