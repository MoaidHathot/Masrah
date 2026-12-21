using System.Numerics;
using Masrah.Creative;
using Masrah.Workspaces;
using static Masrah.Playground.Showroom;
using static System.MathF;

namespace Masrah.Playground;

/// <summary>One command map, six ways to run it. Every control changes the live concert.</summary>
public sealed class Lumina : Scene
{
    private static readonly (string Name, Rgb A, Rgb B)[] Looks =
    [
        ("ULTRAVIOLET", Rgb.Hex(0xa547ff), Rgb.Hex(0x12efff)),
        ("SOLAR FLARE", Rgb.Hex(0xff2869), Rgb.Hex(0xffb235)),
        ("POLAR LIGHT", Rgb.Hex(0x3e7cff), Rgb.Hex(0x27ffaf))
    ];
    private readonly CommandMap map;
    private readonly CommandPalette palette;
    private readonly Menu menu;
    private readonly ContextMenu context;
    private readonly Slider gain = new Slider("gain", 0, 1, .05, .85).Label("Power");
    private readonly Slider rate = new Slider("speed", .1, 3, .1, 1).Label("Speed");
    private readonly Toggle beams = new Toggle("beams").Label("Lasers");
    private readonly Toggle crowd = new Toggle("crowd").Label("Crowd");
    private readonly Dialog confirm = new("blackout", "End the set?", "Black out the rig and stop playback?  Tab to confirm.");
    private readonly Emitter stars = Emitter.Preset(ParticleStyle.Fireworks, 560, 12);
    private readonly EffectStack grade = new EffectStack().Bloom(2, .65f, .7f).Vignette(.23f);
    private readonly Toolbar toolbar;
    private readonly SplitPane desk;
    private double clock;
    private bool hold, dark;
    private int look, fired;
    private string notice = "Try L to change the rig, then G F for a finale. Press F3 to search commands.";
    public int Fired => fired;
    public string Look => Looks[look].Name;

    public Lumina()
    {
        beams.Value = crowd.Value = true;
        map = new(
            Command.Create("look", "Next look", () => { look = (look + 1) % Looks.Length; notice = $"Look loaded: {Look}"; }).Shortcut("L"),
            Command.Create("burst", "Burst", Fire).Shortcut("B").When(() => !dark),
            Command.Create("pause", "Play / hold", () => { hold = !hold; notice = hold ? "Time held. The mixing controls are still live." : "Playing"; }).Shortcut("P"),
            Command.Create("finale", "Finale", () => { hold = dark = false; gain.Value = 1; beams.Value = true; Fire(); Fire(); notice = "FINALE  /  Both cues fired together"; }).Shortcut("G F"),
            Command.Create("stop", "Blackout", () => confirm.Open()).Shortcut("G X").When(() => !dark),
            Command.Create("reset", "Reset rig", Reset).Shortcut("G R"),
            Command.Create("bind", "Rebind burst", Rebind).Shortcut("J"),
            Command.Create("find", "Commands", Search).Shortcut("F3"));
        palette = map.Palette("search");
        menu = map.Menu("cues");
        toolbar = new("row", map);
        context = new("local", map["burst"], map["look"], map["finale"], map["reset"]);
        desk = new("console-width", Edge.Right, 32, new View(32, 30, ConsoleView)) { Minimum = 28, Reserve = 42, HideBelow = 76 };
        confirm.Closed += ok => { if (ok) { dark = true; notice = "BLACKOUT  /  Burst disabled. G R to reset."; } };
    }
    private void Search() => palette.Open();
    private void Reset()
    {
        hold = dark = false;
        clock = 0;
        stars.Reset();
        look = fired = 0;
        gain.Value = .85; rate.Value = 1;
        crowd.Value = beams.Value = true;
        notice = "Reset rig  /  Ready";
    }
    private void Rebind()
    {
        var key = map["burst"].Gesture == "B" ? "K" : "B";
        map["burst"].Shortcut(key);
        notice = $"Burst rebound to {key}. Check the palette and shortcut bar.";
    }
    private void Fire()
    {
        fired++;
        stars.Burst(165);
        notice = $"Burst {fired:D2} fired   /   press J to remap its key";
    }
    private void ConsoleView(Frame f, Rect area)
    {
        var box = Card(f, area.Inset(1, 0), "01   MIXER", Mint);
        f.Widget(gain, box.Row(1));
        f.Widget(rate, box.Row(3));
        var (l, r) = box.Row(5).SplitLeft(box.Width / 2, 1);
        f.Widget(beams, l); f.Widget(crowd, r);
        f.Text(box.Row(7), "02   CUE LIST", Iris, CellStyle.Bold);
        f.Widget(menu, box.Row(9, 8));
        if (box.Height < 21) return;
        f.Text(box.Row(18), "03   ROUTING", Ice, CellStyle.Bold);
        f.Text(box.Row(20), "Same command, same state:", Rgb.White);
        f.Text(box.Row(21), "keys / palette / cue list", Muted);
        f.Text(box.Row(22), "button / bar / menu", Muted);
        if (box.Height > 25) f.Button("fire-button", box.Row(box.Height - 3, 3), map["burst"]);
    }
    private void Paint(Frame f, Rect area)
    {
        if (area.IsEmpty) return;
        var layer = f.Artwork(area, Rgb.Hex(0x080719), still: hold || dark);
        var image = layer.Surface;
        var a = Looks[look].A.ToVector();
        var b = Looks[look].B.ToVector();
        var w = image.Width; var h = image.Height;
        var t = (float)clock;
        var beat = .5f + .5f * Cos(12 * t);
        var level = (float)gain.Value;
        stars.Origin = new(area.Width, area.Height * 4 * .42f);
        if (!dark)
        {
            // A bank of moving light cones and their reflections, sampled in one pass.
            Span<float> heads = stackalloc float[12];
            for (var k = 0; k < heads.Length; k++) heads[k] = .5f + .47f * Sin(t * 1.3f + k * .44f);
            for (var j = 0; j < h; j++)
            {
                var row = image.Row(j);
                var v = j / (float)h;
                var d = v < .72f ? .72f - v : (v - .72f) * 1.8f;
                for (var k = 0; k < 12; k++)
                {
                    var from = (k + .5f) / 12;
                    var x = (from + (heads[k] - from) * d * 1.5f) * w;
                    var radius = Math.Max(1.5f, w * (.005f + d * .078f));
                    var tint = (k % 2 == 0 ? a : b) * ((1 - d) * level * (v > .72f ? .25f : .47f));
                    for (var i = Math.Max(0, (int)(x - radius)); i < Math.Min(w, x + radius); i++)
                    {
                        var gap = Abs(i - x);
                        var strength = Math.Max(0, 1 - gap / radius);
                        row[i] += tint * (strength * strength + (beams.Value && gap < .75f ? .9f : 0));
                    }
                }
            }
            var pen = new Sketch(image);
            for (var k = 0; k < 12; k++) image.Glow((k + .5f) * w / 12, h * .72f, k % 2 == 0 ? a : b, w * .043f, level * (.6f + beat));
            var rotor = new Drawing2D(image);
            rotor.Translate(w * .5f, h * .41f);
            rotor.Scale(Math.Min(w, h) * .25f);
            for (var k = 0; k < 5; k++)
            {
                using var saved = rotor.Save();
                rotor.Rotate(t * (.2f + k * .08f) + k * .25f);
                rotor.Scale(1 - k * .16f);
                rotor.Stroke([new(0, -1), new(.9f, .6f), new(-.9f, .6f)], k % 2 == 0 ? Looks[look].B : Rgb.White, .07f, true, opacity: level);
            }
            image.Glow(w * .5f, h * .41f, b, h * .19f, (.22f + beat * .42f) * level);
            if (crowd.Value)
            {
                for (var i = 0; i < 82; i++)
                {
                    var x = i * 47 % 83 * w / 82f;
                    var y = h * (.8f + .1f * (i % 5) / 5 + .025f * Sin(t * 6 + i));
                    var r = Math.Max(1.2f, h * .024f);
                    pen.Circle(x, y, r, new(.025f, .04f, .12f));
                    pen.Capsule(x, y + r, x, h, r * 1.5f, new(.025f, .04f, .12f));
                    if (i % 4 != 0) continue;
                    var hand = x + 2 * r * Cos(t * 2 + i);
                    pen.Capsule(x, y + r, hand, y - 3 * r, r * .4f, new(.025f, .04f, .12f));
                    image.Glow(hand, y - r * 3, i % 8 == 0 ? a : b, r * .45f, 1.5f);
                }
            }
            if (!hold) stars.Update(f.Delta);
            stars.Draw(image, layer.PixelScale);
            grade.Apply(image);
        }
        layer.Present();
    }
    public override void Draw(Frame f)
    {
        Head(f, "L U M I N A", "LIVE SHOW CONTROL    /    UNIFIED COMMANDS", Mint);
        if (f.Bounds.Width < 34 || f.Bounds.Height < 14) { f.Text(f.Bounds.Row(2), "LUMINA   /   resize to 34 x 14"); return; }
        f.UseCommands(map);
        if (!hold && !dark) clock += f.Delta.TotalSeconds * rate.Value;
        var work = f.Bounds.Row(3, f.Bounds.Height - 8);
        var stage = desk.Arrange(f, work);
        var body = Card(f, stage.Inset(1, 0), $"{Look}    /    {(dark ? "DARK" : hold ? "HOLD" : "LIVE")}    /    {fired:D2} CUES", Looks[look].B);
        var art = body.Row(0, body.Height - 3);
        Paint(f, art);
        var bar = body.Row(body.Height - 2);
        var width = bar.Width / 3;
        for (var i = 0; i < 3; i++)
        {
            var item = Looks[i];
            if (Chip(f, new(bar.X + i * width, bar.Y, width - 1, 1), $"look{i}", item.Name, item.B, i == look)) look = i;
        }
        f.Text(f.Bounds.Row(1).Inset(2, 0), $"{Look}    BPM 114    LIGHTS {(beams.Value ? "ON" : "OFF")}", Iris);
        f.Widget(toolbar, f.Bounds.Row(f.Bounds.Height - 4).Inset(2, 0));
        Status(f, notice, " F3 commands   L look   J rebind   G F finale   G X blackout   G R reset   Right-click stage");
        f.Widget(context, art);
        f.Center(palette);
        f.Center(confirm);
        if (!hold && !dark && !f.Paused) f.RequestNextFrame("Live rig");
    }
}
