using System.Numerics;

namespace Masrah.Examples;

public enum Shot { Tour = -1, Flight, Waterline, Dive }

/// <summary>Auto follows the live frame budget. The fixed levels run from cells to physical pixels.</summary>
public enum SoundingsDetail { Auto, Cells, Low, Medium, High, Native }

/// <summary>One continuous camera move from the Seattle skyline into Puget Sound.</summary>
public sealed partial class Soundings : Scene
{
    partial void DrawVectors(Frame frame, double seconds, bool dark, bool showers, ref bool rendered);
    private readonly Tabs shots = Tabs.Create("camera").Options("1 Flight", "2 Waterline", "3 Dive");
    private readonly CommandPalette helm;
    private readonly FieldGuide guide = new();
    private Bay? bay;
    private readonly bool film;
    private bool tour, night, rain, serial, held;
    private int selected;
    private double depth, from, movedAt = double.NegativeInfinity, pingAt = double.NegativeInfinity;
    private Vector2 ping;

    public SoundingsDetail Detail { get; set; }
    internal bool NativeView => backdrop is not null;

    public Soundings(Shot shot = Shot.Tour, bool night = false, bool serial = false, bool rain = false, bool film = false)
    {
        this.film = film;
        Configure(shot, night, serial, rain);
        helm = new CommandPalette("helm",
            new("Fly over Elliott Bay", () => SetView(0)),
            new("Meet the pod at the waterline", () => SetView(1)),
            new("Dive into the kelp forest", () => SetView(2)),
            new("Run the twenty-second tour", () => tour = true),
            new("Switch sunset / aurora", () => this.night = !this.night),
            new("Toggle Seattle rain", () => this.rain = !this.rain),
            new("Open the field guide", () => guide.Show(0, false)),
            new("Send a sonar pulse", () => Ping(160, 108)),
            new("Lower detail (-)", () => StepDetail(-1)),
            new("Raise detail (+)", () => StepDetail(1)),
            new("Automatic detail (A)", () => Detail = SoundingsDetail.Auto),
            new("Toggle HD artwork / cells", ToggleDetail),
            new("Toggle ordered / parallel light shader", () => this.serial = !this.serial),
            new("Inspect changed cells", () => Stage.Diagnostics.XRay = !Stage.Diagnostics.XRay));
    }

    internal void Configure(Shot shot, bool night, bool serial, bool rain)
    {
        this.night = night;
        this.serial = serial;
        this.rain = rain;
        tour = shot == Shot.Tour;
        selected = shots.SelectedIndex = tour ? 1 : (int)shot;
        depth = selected;
    }

    public Stage Create(int fps = 60, bool ascii = false) => Masrah.Stage.Create()
        .WithDisplay(new(Fps: fps, Ascii: ascii, NoMouse: false)).EnableDiagnostics()
        .AddScene(this).Intercept(Handle);

    internal bool Capturing => helm.IsOpen || guide.Choosing;

    internal static SoundingsDetail ParseDetail(string value) => value.ToLowerInvariant() switch
    {
        "auto" => SoundingsDetail.Auto,
        "cells" => SoundingsDetail.Cells,
        "low" => SoundingsDetail.Low,
        "medium" => SoundingsDetail.Medium,
        "high" => SoundingsDetail.High,
        "native" => SoundingsDetail.Native,
        _ => throw new ArgumentException("--detail must be auto, cells, low, medium, high or native.")
    };

    private SoundingsDetail SelectedDetail => Detail == SoundingsDetail.Auto ? automatic : Detail;

    private void StepDetail(int step) => Detail = (SoundingsDetail)Math.Clamp((int)SelectedDetail + step,
        (int)SoundingsDetail.Cells, (int)ceiling);

    private void ToggleDetail() => Detail = SelectedDetail == ceiling ? SoundingsDetail.Cells : ceiling;

    public override void Leave() => ResetPicture();

    internal bool Handle(InputEvent input)
    {
        if (Capturing || input is not KeyInput key || key.Control || key.Alt) return false;
        if (key.Char is '+' or '=' || key.Key is ConsoleKey.Add or ConsoleKey.OemPlus) { StepDetail(1); return true; }
        if (key.Char == '-' || key.Key is ConsoleKey.Subtract or ConsoleKey.OemMinus) { StepDetail(-1); return true; }
        switch (key.Key)
        {
            case ConsoleKey.D1 or ConsoleKey.D2 or ConsoleKey.D3: SetView(key.Key - ConsoleKey.D1); break;
            case ConsoleKey.Spacebar: Stage.Paused = !Stage.Paused; break;
            case ConsoleKey.T: tour = !tour; if (!tour) SetView(selected); break;
            case ConsoleKey.N: night = !night; break;
            case ConsoleKey.R: rain = !rain; break;
            case ConsoleKey.H: ToggleDetail(); break;
            case ConsoleKey.A: Detail = SoundingsDetail.Auto; break;
            case ConsoleKey.P: serial = !serial; break;
            case ConsoleKey.S: Ping(160, 108); break;
            case ConsoleKey.G when !guide.Open: guide.Show(0, false); break;
            case ConsoleKey.Escape or ConsoleKey.G when guide.Open:
                guide.Close();
                Stage.Input.Focus("camera");
                break;
            case ConsoleKey.C: helm.Open(); break;
            case ConsoleKey.Q: Stage.Quit(); break;
            default: return false;
        }
        return true;
    }

    private void SetView(int index)
    {
        tour = false;
        selected = shots.SelectedIndex = index;
        movedAt = double.NaN;
        from = depth;
    }

    private void Ping(float x, float y)
    {
        ping = new(x, y);
        pingAt = double.NaN;
    }

    private static double Tour(double t) => t switch
    {
        < 3 => 1,
        < 5 => 1 - Easing.Smooth((t - 3) / 2),
        < 8 => 0,
        < 12 => 2 * Easing.Smooth((t - 8) / 4),
        < 16 => 2,
        < 19 => 2 - Easing.Smooth((t - 16) / 3),
        _ => 1
    };

    public override void Draw(Frame f)
    {
        var w = f.Bounds.Width;
        var rows = f.Bounds.Height - 2;
        if (w < 42 || rows < 12)
        {
            ResetPicture();
            f.Text(f.Bounds, "SOUNDINGS / resize to 42 x 14");
            return;
        }
        var time = f.Seconds % 20;
        if (shots.SelectedIndex != selected) SetView(shots.SelectedIndex);
        if (double.IsNaN(movedAt))
        {
            // Choosing a shot while held should settle immediately, not replay
            // an old camera move when the animation clock resumes.
            movedAt = f.Paused ? double.NegativeInfinity : f.Seconds;
        }
        if (tour)
        {
            depth = Tour(time);
            selected = shots.SelectedIndex = (int)Math.Round(depth);
        }
        else
        {
            var duration = .45 + Math.Abs(selected - from) * .72;
            var u = f.Snapshot ? 1 : Math.Clamp((f.Seconds - movedAt) / duration, 0, 1);
            depth = from + (selected - from) * Easing.Smooth(u);
        }
        if (f.Input.Activated("sound"))
        {
            // Use the displayed sheet, including any subcell padding cropped
            // from its right and bottom edges, rather than the next camera pose.
            var pitch = NativeView ? exposure.Samples : new CellPixels(2, 4);
            var x = (f.Input.MouseX + .5f) * pitch.Width * 320 / (backdrop is null ? w * 2 : bay!.Width);
            var y = (f.Input.MouseY + .5f) * pitch.Height * 180 / (backdrop is null ? rows * 4 : bay!.Height);
            var id = bay?.Identify(x, y) ?? -1;
            if (id < 0) Ping(x, y);
            else guide.Show(id, x > 160);
        }
        if (double.IsNaN(pingAt)) pingAt = f.Seconds;

        // Only the recording re-cues traffic, while the camera is entirely underwater.
        // Live crossings keep their own clocks through every camera loop.
        var seconds = film ? (time >= 14 ? time - 20 : time) : f.Seconds;
        var showers = rain || film && time is >= 7.9 and < 12;
        var dark = night || film && time >= 14;
        var vector = false;
        DrawVectors(f, seconds, dark, showers, ref vector);
        if (!vector && !DrawNative(f, w, rows, seconds, dark, showers))
        {
            backdrop = null;
            var surface = DrawBay(f, w, rows, seconds, dark, showers);
            surface.Present(f.Canvas, 0, 0, f.Theme.Background);
        }
        f.Canvas.Register(f.Bounds.Row(0, rows), "sound");
        Dock(f, w, rows, showers, vector);
        guide.Draw(f, rows);
        f.Center(helm);
        if (!f.Paused) f.RequestNextFrame();
        if (held != f.Paused && f.Paused) f.RedrawAfter(TimeSpan.FromMilliseconds(80));
        held = f.Paused;
    }

    private PixelSurface DrawBay(Frame f, int columns, int rows, double seconds, bool dark, bool showers)
    {
        var surface = f.Surface(columns, rows);
        if (bay is null || bay.Width != surface.Width || bay.Height != surface.Height) bay = new Bay(columns, rows);
        bay.Draw(surface, (float)depth, seconds, dark, showers, serial, ping, (float)(f.Seconds - pingAt));
        return surface;
    }

    private void Dock(Frame f, int width, int y, bool showers, bool vector)
    {
        var t = f.Theme;
        var left = width >= 110 ? 42 : width >= 85 ? 21 : 0;
        var tabsWidth = Math.Min(width - 10, 36);
        if (left > 0) f.Canvas.Text(1, y, "S O U N D I N G S", t.Primary, CellStyle.Bold);
        if (left >= 42) f.Canvas.Text(21, y, "PUGET SOUND  /  WA", t.Text);
        f.Widget(shots, new Rect(left, y, tabsWidth, 1));
        var mode = f.Paused ? "HOLD" : tour ? "TOUR" : "LIVE";
        if (width >= 78) f.Canvas.Text(width - 6, y, mode, t.Accent, CellStyle.Bold);
        if (width >= 78 && showers) f.Canvas.Text(width - 13, y, "RAIN", t.Primary, CellStyle.Bold);
        int status = left + tabsWidth + 1;
        var room = width - status - (width < 78 ? 1 : showers ? 14 : 7);
        var label = vector ? "VECTOR" : DetailLabel(room);
        f.Canvas.Text(status, y, label, t.Primary, maxWidth: room);
        int used = label.Length;
        if (!vector && liveFps > 0 && room - used >= 8)
        {
            f.Canvas.Text(status + used + 1, y, $"{liveFps,3} FPS", t.Muted);
            used += 8;
        }
        if (!vector && width >= 110 && room - used >= 11)
            f.Canvas.Text(status + used + 2, y, depth < .135 ? "SKY CACHE" : serial ? "ORDERED" : "PARALLEL", t.Muted);
        var shortcut = NativeView && exposure.Level == ceiling ? "H cells" : "H HD";
        var keys = vector && width >= 108 ? "Space hold  T tour  N night  R rain  S pulse  G guide  C commands  X x-ray  F stats  Esc close"
            : vector ? "Space hold  T tour  N night  G guide  Esc"
            : width >= 146 ? $"Space hold  +/- detail  A auto  {shortcut}  T tour  N night  R rain  S pulse  G guide  C commands  P shader  X x-ray  F stats"
            : width >= 108 ? $"Space hold  +/- detail  A auto  {shortcut}  T tour  N night  R rain  G guide  C menu"
            : width >= 72 ? $"Space hold  +/- detail  A auto  {shortcut}  G guide"
            : $"+/- detail  A auto  {shortcut}  Space hold";
        f.Text(f.Bounds.Row(y + 1).Inset(1, 0), keys, t.Muted);
    }
}
