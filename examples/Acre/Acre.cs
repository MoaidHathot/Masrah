using System.Numerics;

namespace Masrah.Examples;

public enum AcreStop { Tour = -1, Port, Khan, Tunnel }

/// <summary>Lanterns of Acre: three illustrated views joined by an expanding stone arch.</summary>
public sealed partial class Acre : Scene
{
    partial void Project(Frame f, AcreStop from, AcreStop to, float progress, float time, Vector2 pointer, ref bool rendered);
    private readonly Tabs views = Tabs.Create("acre-view").Options("1 Port", "2 Khan", "3 Tunnel");
    private readonly CommandPalette itinerary;
    private readonly Postcards cards = new();
    private AcreArt? art;
    private (AcreStop From, AcreStop To, float Amount, float Time, float Light, bool Lamps, Vector2 Pointer) last;
    private AcreStop selected, previous;
    private bool touring, serial, lamps = true, held;
    private bool? night;
    private float twilight;
    private double change = double.NegativeInfinity;
    internal bool Capturing => itinerary.IsOpen || cards.Choosing;

    public Acre(AcreStop view = AcreStop.Tour, bool night = false, bool serial = false)
    {
        Configure(view, night, serial);
        itinerary = new CommandPalette("itinerary",
            new("Sail into the old port", () => Visit(AcreStop.Port)),
            new("Walk the Khan al-Umdan courtyard", () => Visit(AcreStop.Khan)),
            new("Enter the Templars' Tunnel", () => Visit(AcreStop.Tunnel)),
            new("Tour the Old City", Tour),
            new("Switch sunset / moonlight", ToggleNight),
            new("Light or extinguish lanterns", () => lamps = !lamps),
            new("Read a postcard", () => cards.Open(selected)),
            new("Toggle parallel tunnel shader", () => this.serial = !this.serial));
    }

    public Stage Create() => Masrah.Stage.Create().WithMouse().WithAdaptiveQuality().EnableDiagnostics().AddScene(this).Intercept(Handle);
    public override void Leave() => art = null;

    internal void Configure(AcreStop view, bool moonlight, bool ordered)
    {
        touring = view == AcreStop.Tour;
        selected = previous = touring ? AcreStop.Port : view;
        views.SelectedIndex = (int)selected;
        night = moonlight ? true : null;
        serial = ordered;
    }

    private void Visit(AcreStop view)
    {
        touring = false;
        previous = selected;
        selected = view;
        views.SelectedIndex = (int)view;
        night ??= twilight >= .5f;
        change = double.NaN;
    }

    private void Tour()
    {
        touring = true;
        night = null;
    }

    private void ToggleNight() => night = !(night ?? twilight >= .5f);

    internal bool Handle(InputEvent input)
    {
        if (Capturing || input is not KeyInput key || key.Control || key.Alt) return false;
        if (Stage.Quality.Handle(key)) return true;
        switch (key.Key)
        {
            case ConsoleKey.D1 or ConsoleKey.D2 or ConsoleKey.D3: Visit((AcreStop)(key.Key - ConsoleKey.D1)); break;
            case ConsoleKey.Spacebar: Stage.Paused = !Stage.Paused; break;
            case ConsoleKey.T: if (touring) Visit(selected); else Tour(); break;
            case ConsoleKey.N: ToggleNight(); break;
            case ConsoleKey.P: serial = !serial; break;
            case ConsoleKey.L: lamps = !lamps; break;
            case ConsoleKey.G when !cards.Visible: cards.Open(selected); break;
            case ConsoleKey.G or ConsoleKey.Escape when cards.Visible:
                cards.Close();
                Stage.Input.Focus("acre-view");
                break;
            case ConsoleKey.C: itinerary.Open(); break;
            case ConsoleKey.Q: Stage.Quit(); break;
            default: return false;
        }
        return true;
    }

    private static (AcreStop From, AcreStop To, double Progress) Passage(double t) => t switch
    {
        < 5 => (AcreStop.Port, AcreStop.Port, 1),
        < 6.5 => (AcreStop.Port, AcreStop.Khan, (t - 5) / 1.5),
        < 11 => (AcreStop.Khan, AcreStop.Khan, 1),
        < 12.5 => (AcreStop.Khan, AcreStop.Tunnel, (t - 11) / 1.5),
        < 16.5 => (AcreStop.Tunnel, AcreStop.Tunnel, 1),
        < 18 => (AcreStop.Tunnel, AcreStop.Port, (t - 16.5) / 1.5),
        _ => (AcreStop.Port, AcreStop.Port, 1)
    };

    public override void Draw(Frame f)
    {
        var width = f.Bounds.Width;
        var rows = f.Bounds.Height - 2;
        if (width < 42 || rows < 12)
        {
            f.Text(f.Bounds, "ACRE / resize to 42 x 14");
            return;
        }
        if ((int)selected != views.SelectedIndex) Visit((AcreStop)views.SelectedIndex);
        var t = f.Seconds % 20;
        if (double.IsNaN(change)) change = f.Paused || f.Snapshot ? double.NegativeInfinity : f.Seconds;
        var (from, to, progress) = touring ? Passage(t) : (previous, selected, Math.Clamp((f.Seconds - change) / .85, 0, 1));
        if (touring)
        {
            selected = progress < .5 ? from : to;
            views.SelectedIndex = (int)selected;
        }
        twilight = night.HasValue ? (night.Value ? 1 : 0) : (float)Easing.Smooth(Math.Clamp(Math.Min((t - 7.5) / 2, 20 - t), 0, 1));
        var mouse = new Vector2((f.Input.MouseX + .5f) / width, (f.Input.MouseY + .5f) / rows);
        if (f.Input.Activated("acre-picture")) cards.Open(selected, mouse.X, mouse.Y);
        var pointer = cards.Visible || itinerary.IsOpen || !f.Bounds.Row(0, rows).Contains(f.Input.MouseX, f.Input.MouseY)
            ? new Vector2(-1) : mouse;
        bool projected = false;
        var amount = (float)Easing.Smooth(progress);
        Project(f, from, to, amount, (float)t, pointer, ref projected);
        if (!projected)
        {
            var layer = f.Artwork(f.Bounds.Row(0, rows), level: cards.Visible || itinerary.IsOpen ? Quality.Cells : null);
            var view = (from, to, amount, (float)t, twilight, lamps, pointer);
            if (last != view || !layer.TryReuse())
            {
                if (art is null || art.Columns != layer.Columns || art.Rows != layer.Rows) art = new(layer.Columns, layer.Rows);
                layer.Present(art.Draw(from, to, amount, (float)t, twilight, lamps, serial, pointer));
                last = view;
            }
        }
        f.Canvas.Register(f.Bounds.Row(0, rows), "acre-picture");
        Dock(f, width, rows, projected);
        cards.Draw(f, rows);
        f.Center(itinerary);
        if (!f.Paused) f.RequestNextFrame();
        if (f.Paused && !held) f.RedrawAfter(80.Milliseconds());
        held = f.Paused;
    }

    private void Dock(Frame f, int w, int y, bool projected)
    {
        var t = f.Theme;
        var left = w >= 96 ? 32 : 10;
        f.Canvas.Text(1, y, "A C R E", t.Warning, CellStyle.Bold);
        if (left > 10) f.Canvas.Text(11, y, "OLD CITY / ISRAEL", t.Text);
        f.Widget(views, new(left, y, Math.Min(w - left, 36), 1));
        if (w >= 96)
        {
            var location = selected switch { AcreStop.Port => "OLD PORT", AcreStop.Khan => "KHAN AL-UMDAN", _ => "TEMPLARS' TUNNEL" };
            f.Canvas.Text(w - 26, y, location, t.Accent, CellStyle.Bold);
        }
        if (w >= 60) f.Canvas.Text(w - 6, y, f.Paused ? "HOLD" : touring ? "TOUR" : "LIVE", t.Warning);
        if (!projected && w >= 112) f.Canvas.Text(70, y, f.Quality.Label(w - 97), t.Primary);
        var keys = projected ? "Space hold   T tour   N night   L lanterns   G postcards   C commands   X x-ray   F stats"
            : w >= 127 ? "Space hold  +/- detail  A auto  H HD  T tour  N night  L lamps  G postcards  C commands  P shader  X x-ray  F stats"
            : w >= 105 ? "Space hold  +/- detail  A auto  T tour  N night  L lamps  G postcards  C commands  P shader"
            : w >= 76 ? "Space hold   T tour   N night   L lamps   G postcards   C commands   Esc"
            : "Space hold  T tour  N night  L lamps  G";
        f.Text(f.Bounds.Row(y + 1).Inset(1, 0), keys, t.Muted);
        if (!projected && w >= 105 && selected == AcreStop.Tunnel) f.Canvas.Text(w - 10, y + 1, serial ? "ORDERED" : "PARALLEL", t.Primary);
    }
}
