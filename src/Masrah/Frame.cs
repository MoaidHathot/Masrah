using System.Numerics;

namespace Masrah;

/// <summary>An immediate-mode view of one frame. Do not retain its buffers or draw from a worker thread.</summary>
public sealed class Frame
{
    private readonly Stage stage;
    private readonly Dictionary<string, Canvas> layers = new(StringComparer.Ordinal);
    private readonly List<PixelSurface> surfaces = [];
    private int nextSurface;
    internal Frame(Stage stage) => this.stage = stage;

    public Canvas Canvas { get; private set; } = new(1, 1);
    public Rect Bounds => Canvas.Bounds;
    public Theme Theme => stage.Theme;
    public FrameInput Input { get; } = new();
    public IReadOnlyList<object> Messages => stage.Messages;
    public TimeSpan Time { get; internal set; }
    public TimeSpan Delta { get; internal set; }
    public TimeSpan Elapsed { get; internal set; }
    public double Seconds => Time.TotalSeconds;
    public bool Paused { get => stage.Paused; set => stage.Paused = value; }
    public bool Snapshot { get; internal set; }
    public bool Resized { get; private set; }
    public TerminalCapabilities Capabilities { get; internal set; } = new(ColorMode.TrueColor, false, false, false, false);
    public CellPixels? CellSize { get; internal set; }
    public bool ReducedMotion => stage.ReducedMotion;
    public Spotlight Diagnostics => stage.Diagnostics;
    public void NextTheme() => stage.NextTheme();
    public void Quit() => stage.Quit();
    public void RequestNextFrame() => stage.RequestNextFrame();
    public void RedrawAfter(TimeSpan delay) => stage.RedrawAfter(delay);
    public void Seek(TimeSpan time) => stage.Seek(time);
    public void NavigateTo<T>(Transition? transition = null) where T : Scene => stage.NavigateTo<T>(transition);

    internal void Begin(int width, int height, bool ascii, bool native, IReadOnlyList<InputEvent> events)
    {
        nextSurface = 0;
        Resized = width != Canvas.Width || height != Canvas.Height || Canvas.Ascii != ascii;
        Input.Begin(events, Canvas, Seconds);
        if (Resized)
        {
            Canvas = new Canvas(width, height) { Ascii = ascii };
            layers.Clear();
            surfaces.Clear();
        }
        Canvas.NativeImages = native && !ascii && !Snapshot;
        Canvas.Clear(Theme.Background);
    }

    public Rect Panel(string title) => Panel(Bounds, title);
    public Rect Panel(Rect area, string title, bool focused = false)
    {
        Canvas.Occlude(area);
        Widgets.Panel(Canvas, area, title, Theme, Theme.Panel, focused);
        return area.Inset(2, 1);
    }

    public void Text(Rect area, string text, Rgb? color = null, CellStyle style = CellStyle.None, string? link = null)
    {
        if (!area.IsEmpty) Canvas.Text(area.X, area.Y, text, color ?? Theme.Text, style, area.Width, link: link);
    }

    public void Image(Rect area, RgbImage image, ImageFit fit = ImageFit.Contain, float cornerRadius = 0, Rgb? matte = null)
        => Canvas.Image(area, image, fit, matte, cornerRadius);

    public void Progress(Rect area, double? value)
    {
        if (area.IsEmpty) return;
        Widgets.Progress(Canvas, area.X, area.Y, area.Width, value, Theme, Seconds, Theme.Panel);
        RequestNextFrame();
    }

    public bool Button(string id, Rect area, string label, bool enabled = true)
    {
        if (area.IsEmpty) return false;
        var pressed = enabled && Input.Activated(id);
        if (enabled) Input.Register(id, null);
        Widgets.Button(Canvas, area, label, Theme, Seconds, Input.Focused == id, Input.Hovered == id, pressed, enabled, id);
        if (enabled) RequestNextFrame();
        if (pressed) RedrawAfter(TimeSpan.FromMilliseconds(80));
        return pressed;
    }

    public bool Field(string id, Rect area, TextField field, string label, string placeholder = "", bool valid = true)
    {
        if (area.IsEmpty) return false;
        Input.Register(id, field);
        Canvas.PushClip(area);
        try
        {
            Widgets.Field(Canvas, area, label, null, field, placeholder, Theme, Seconds, Input.Focused == id,
                Input.Hovered == id, valid, id, Theme.Panel);
        }
        finally { Canvas.PopClip(); }
        if (Input.Focused == id && !Paused) RedrawAfter(TimeSpan.FromMilliseconds(160));
        return Input.Activated(id);
    }

    public void Center(IWidget widget) => widget.Draw(this, Bounds.Center(widget.Width, widget.Height));
    public void Render(IWidget widget) => widget.Draw(this, Bounds);

    /// <summary>Draw one independent, stateful actor in a clipped viewport.</summary>
    public void Actor(IActor actor, Rect area)
    {
        if (area.IsEmpty) return;
        Canvas.PushClip(area);
        try { if (actor.Draw(this, area)) RequestNextFrame(); }
        finally { Canvas.PopClip(); }
    }

    /// <summary>Samples a tween and keeps the frame loop alive only while it is moving.</summary>
    public double Sample(Tween tween, double start = 0)
    {
        var local = Seconds - start;
        if (local < tween.Length) RequestNextFrame();
        return tween.At(ReducedMotion && !tween.Repeats ? tween.Length : local);
    }

    public void Scroll(Rect area, ScrollState state, int contentHeight, Action<Canvas, Rect> draw)
    {
        if (area.IsEmpty) return;
        state.Update(area, contentHeight, Input.Events, !Input.Editing);
        Canvas.PushClip(area);
        try { draw(Canvas, new Rect(area.X, area.Y - state.Offset, area.Width - (state.Maximum > 0 ? 1 : 0), contentHeight)); }
        finally { Canvas.PopClip(); }
        if (state.Maximum <= 0) return;
        var thumb = Math.Max(1, (int)((long)area.Height * area.Height / contentHeight));
        var top = (int)((long)(area.Height - thumb) * state.Offset / state.Maximum);
        for (var i = 0; i < area.Height; i++)
        {
            var active = i >= top && i < top + thumb;
            Canvas.Set(area.Right - 1, area.Y + i, Canvas.Ascii ? active ? '#' : '|' : active ? '█' : '│',
                active ? Theme.Primary : Theme.Muted);
        }
    }

    /// <summary>Borrow a cleared pixel surface until the end of this frame. Present it with surface.Present.</summary>
    public PixelSurface Surface(int columns, int rows, Rgb? background = null)
    {
        if (nextSurface == surfaces.Count) surfaces.Add(new PixelSurface(columns, rows));
        var surface = surfaces[nextSurface];
        if (surface.Columns != columns || surface.Rows != rows)
            surfaces[nextSurface] = surface = new PixelSurface(columns, rows);
        nextSurface++;
        surface.Clear((background ?? Theme.Background).ToVector());
        return surface;
    }

    public void Pixels(Rect area, Action<PixelSurface> draw, PixelMode mode = PixelMode.Quadrants, Rgb? paper = null)
    {
        if (area.IsEmpty) return;
        var surface = Surface(area.Width, area.Height, paper);
        draw(surface);
        surface.Present(Canvas, area.X, area.Y, paper ?? Theme.Background, mode);
    }

    public void Shader(Rect area, Func<Pixel, Rgb> shader, PixelMode mode = PixelMode.Quadrants)
        => Shade(area, shader, mode, parallel: false);

    /// <summary>For expensive, independent pixel functions. Capture immutable values, not the frame.</summary>
    public void ParallelShader(Rect area, Func<Pixel, Rgb> shader, PixelMode mode = PixelMode.Quadrants)
        => Shade(area, shader, mode, parallel: true);

    private void Shade(Rect area, Func<Pixel, Rgb> shader, PixelMode mode, bool parallel)
    {
        if (area.IsEmpty) return;
        var surface = Surface(area.Width, area.Height);
        var mouse = new Vector2((Input.MouseX - area.X) * 2, (Input.MouseY - area.Y) * 4);
        if (parallel) surface.ParallelShader(shader, (float)Seconds, mouse);
        else surface.Shader(shader, (float)Seconds, mouse);
        surface.Present(Canvas, area.X, area.Y, Theme.Background, mode);
        RequestNextFrame();
    }

    /// <summary>Named layers reuse buffers. Cached layers only redraw on first use, resize or invalidation.</summary>
    public Canvas Layer(string id, Action<Canvas> draw, bool cached = false, double opacity = 1)
    {
        var exists = layers.TryGetValue(id, out var layer);
        if (layer is null)
            layers.Add(id, layer = new Canvas(Canvas.Width, Canvas.Height) { Ascii = Canvas.Ascii });
        if (!cached || !exists)
        {
            layer.ClearTransparent();
            draw(layer);
        }
        Canvas.Blit(layer, opacity: opacity);
        return layer;
    }
    public void InvalidateLayer(string id) => layers.Remove(id);
    internal void ResetScene() { layers.Clear(); surfaces.Clear(); Input.Reset(); }
}

/// <summary>Input and focus use hit regions from the last completed frame. Control IDs are stable across resizes.</summary>
public sealed class FrameInput
{
    private readonly List<(string Id, TextField? Field)> controls = [];
    private readonly HashSet<string> activated = new(StringComparer.Ordinal);
    public IReadOnlyList<InputEvent> Events { get; private set; } = Array.Empty<InputEvent>();
    public string? Focused { get; private set; }
    public string? Hovered { get; private set; }
    public int MouseX { get; private set; } = -1;
    public int MouseY { get; private set; } = -1;
    public bool Editing { get; private set; }
    public bool Activated(string id) => activated.Contains(id);
    public bool Pressed(ConsoleKey key)
    {
        for (var i = 0; i < Events.Count; i++)
            if (Events[i] is KeyInput k && k.Key == key) return true;
        return false;
    }

    public void Focus(string id) => Focused = id;
    internal void Reset() { controls.Clear(); activated.Clear(); Focused = Hovered = null; Editing = false; }
    internal void Register(string id, TextField? field)
    {
        Focused ??= id;
        controls.Add((id, field));
        if (id == Focused) Editing = field is not null;
    }
    internal void Finish()
    {
        foreach (var item in controls)
            if (item.Id == Focused) return;
        Focused = controls.Count == 0 ? null : controls[0].Id;
        Editing = controls.Count > 0 && controls[0].Field is not null;
    }
    internal void Begin(IReadOnlyList<InputEvent> events, Canvas last, double now)
    {
        Events = events;
        activated.Clear();
        var focus = -1;
        for (var i = 0; i < controls.Count; i++) if (controls[i].Id == Focused) focus = i;
        for (var i = 0; i < events.Count; i++)
        {
            var editor = focus < 0 ? null : controls[focus].Field;
            switch (events[i])
            {
                case MouseInput m:
                    (MouseX, MouseY) = (m.X, m.Y);
                    Hovered = last.HitTest(m.X, m.Y, out var index);
                    if (m.Kind != MouseKind.Press || m.Button != 0 || Hovered is null) break;
                    focus = controls.FindIndex(c => c.Id == Hovered);
                    if (focus >= 0 && controls[focus].Field is { } field)
                    {
                        var spot = last.Hotspots.Last(h => h.Id == Hovered);
                        field.MoveToColumn(index, Math.Max(0, m.X - spot.Area.X - 2));
                    }
                    else activated.Add(Hovered);
                    break;
                case KeyInput { Key: ConsoleKey.Tab } key when controls.Count > 0:
                    focus = (focus + (key.Shift ? controls.Count - 1 : 1)) % controls.Count;
                    break;
                case KeyInput { Key: ConsoleKey.Enter } when focus >= 0:
                case KeyInput { Key: ConsoleKey.Spacebar } when focus >= 0 && editor is null:
                    activated.Add(controls[focus].Id);
                    break;
                case PasteInput paste: editor?.Insert(paste.Text, now); break;
                case KeyInput key: editor?.Handle(key, now); break;
            }
        }
        Focused = focus < 0 ? null : controls[focus].Id;
        Editing = focus >= 0 && controls[focus].Field is not null;
        controls.Clear();
    }
}
