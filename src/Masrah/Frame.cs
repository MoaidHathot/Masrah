using System.Numerics;

namespace Masrah;

/// <summary>An immediate-mode view of one frame. Do not retain its buffers or draw from a worker thread.</summary>
public sealed partial class Frame
{
    private readonly Stage stage;
    private readonly Dictionary<string, Canvas> layers = new(StringComparer.Ordinal);
    private readonly List<PixelSurface> surfaces = [];
    private CancellationTokenSource? lifetime;
    private int nextSurface;
    internal Frame(Stage stage) => (this.stage, Wake) = (stage, stage.Invalidate);
    /// <summary>Safe to copy to a background producer. Never retain Frame itself.</summary>
    public Action Wake { get; }

    public Canvas Canvas { get; private set; } = new(1, 1);
    public Rect Bounds => Canvas.Bounds;
    public Theme Theme => stage.Theme;
    public FrameInput Input { get; } = new();
    public IReadOnlyList<object> Messages => stage.Messages;
    public TimeSpan Time { get; internal set; }
    public TimeSpan Delta { get; internal set; }
    public TimeSpan Elapsed { get; internal set; }
    /// <summary>Previous console frame in this scene. Null on entry and for headless rendering.</summary>
    public FrameTiming? PreviousTiming { get; internal set; }
    public double Seconds => Time.TotalSeconds;
    public bool Paused { get => stage.Paused; set => stage.Paused = value; }
    public bool Snapshot { get; internal set; }
    public bool Resized { get; private set; }
    public TerminalCapabilities Capabilities { get; internal set; } = new(ColorMode.TrueColor, false, false, false, false);
    public DisplayOptions Display => stage.Display;
    public CellPixels? CellSize { get; internal set; }
    public TerminalGeometry Geometry { get; internal set; } = new(10, 20);
    public TerminalReports? Reports { get; internal set; }
    public ImageProtocol? NativeProtocol { get; internal set; }
    public bool ReducedMotion => Motion >= MotionPolicy.Reduced;
    /// <summary>Cancelled when this scene is replaced or the live stage exits.</summary>
    public CancellationToken SceneToken => (lifetime ??= new()).Token;
    public Spotlight Diagnostics => stage.Diagnostics;
    public void NextTheme() => stage.NextTheme();
    public void Quit() => stage.Quit();
    public void RequestNextFrame() => stage.RequestNextFrame();
    public void RequestNextFrame(string reason) => stage.RequestFrame(reason);
    public void RedrawAfter(TimeSpan delay) => stage.RedrawAfter(delay);
    public void Seek(TimeSpan time) => stage.Seek(time);
    public void NavigateTo<T>(Transition? transition = null) where T : Scene => stage.NavigateTo<T>(transition);

    internal void Begin(int width, int height, bool ascii, bool native, IReadOnlyList<InputEvent> events)
    {
        nextSurface = 0;
        Commands = null;
        Resized = width != Canvas.Width || height != Canvas.Height || Canvas.Ascii != ascii ||
            Canvas.AsciiDecorationsOnly != stage.Display.AsciiDecorationsOnly;
        Input.BeginDraw(events);
        if (Resized)
        {
            Canvas = new Canvas(width, height) { Ascii = ascii, AsciiDecorationsOnly = stage.Display.AsciiDecorationsOnly };
            layers.Clear();
            surfaces.Clear();
        }
        Canvas.Monochrome = Capabilities is { Interactive: true, Colors: ColorMode.None };
        Canvas.NativeImages = native && !ascii && !Snapshot && !Canvas.Monochrome;
        Canvas.Clear(Theme.Background);
        if (stage.AdaptiveArtwork) BeginArtwork();
        Semantics?.Begin(Canvas);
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
        var animate = Motion == MotionPolicy.Full || value is null && Motion == MotionPolicy.InteractionOnly;
        Widgets.Progress(Canvas, area.X, area.Y, area.Width, value, Theme, animate ? Seconds : 0, Theme.Panel);
        if (animate) RequestNextFrame("Progress");
    }

    public bool Button(string id, Rect area, string label, bool enabled = true)
        => DrawButton(id, area, label, enabled, Theme);

    internal bool DrawButton(string id, Rect area, string label, bool enabled, Theme theme)
    {
        if (area.Intersect(Canvas.Clip).IsEmpty) return false;
        if (Canvas.Images.Count != 0) Canvas.Occlude(area.Intersect(Canvas.Clip));
        var pressed = enabled && Input.Activated(id);
        if (enabled) Input.Register(id, area);
        else Semantics?.Register(id, area, null, false);
        if (enabled || Semantics != null) Input.Describe(id, "Button", label);
        var animate = Motion == MotionPolicy.Full || Motion == MotionPolicy.InteractionOnly && (pressed || Input.Hovered == id);
        Widgets.Button(Canvas, area, label, theme, animate ? Seconds : 0, enabled && Input.Focused == id, enabled && Input.Hovered == id, pressed, enabled, id);
        if (enabled && animate) RequestNextFrame(id);
        if (pressed) RedrawAfter(TimeSpan.FromMilliseconds(80));
        return pressed;
    }

    public bool Field(string id, Rect area, TextField field, string label, string placeholder = "", bool valid = true)
        => DrawField(id, area, field, label, placeholder, valid, true, field, Theme);

    internal bool DrawField(string id, Rect area, TextField field, string label, string placeholder,
        bool valid, bool enabled, IControlInput handler, Theme theme)
    {
        if (area.Intersect(Canvas.Clip).IsEmpty) return false;
        if (Canvas.Images.Count != 0) Canvas.Occlude(area.Intersect(Canvas.Clip));
        if (enabled) Input.Register(id, area, handler);
        else Semantics?.Register(id, area, handler, false);
        if (enabled || Semantics != null) Input.Describe(id, field.Masked ? "Password" : "Field", label);
        Canvas.PushClip(area);
        try
        {
            Widgets.DrawField(Canvas, area, label, null, field, placeholder, theme, ReducedMotion ? 0 : Seconds, enabled && Input.Focused == id,
                enabled && Input.Hovered == id, valid, id, theme.Panel, enabled);
        }
        finally { Canvas.PopClip(); }
        if (enabled && Input.Focused == id && !Paused && !ReducedMotion) RedrawAfter(TimeSpan.FromMilliseconds(160));
        return enabled && Input.Activated(id);
    }

    /// <summary>Register a custom control for hit testing, Tab focus and keyboard activation.</summary>
    public ControlState Control(string id, Rect area, IControlInput? handler = null, bool enabled = true)
    {
        var visible = area.Intersect(Canvas.Clip);
        if (visible.IsEmpty) return default;
        if (Canvas.Images.Count != 0) Canvas.Occlude(visible);
        if (!enabled) { Semantics?.Register(id, area, handler, false); return default; }
        var state = Input.Register(id, area, handler);
        Canvas.Register(area, id);
        return state;
    }

    /// <summary>Draw a widget inside a clipped region, including its hit targets.</summary>
    public void Widget(IWidget widget, Rect area)
    {
        if (area.Intersect(Canvas.Clip).IsEmpty) return;
        Canvas.PushClip(area);
        try { widget.Draw(this, area); }
        finally { Canvas.PopClip(); }
    }

    public void Center(IWidget widget) => widget.Draw(this, Bounds.Center(widget.Width, widget.Height));
    public void Render(IWidget widget) => widget.Draw(this, Bounds);

    /// <summary>Draw one independent, stateful actor in a clipped viewport.</summary>
    public void Actor(IActor actor, Rect area)
    {
        if (area.IsEmpty) return;
        Canvas.PushClip(area);
        try { if (actor.Draw(this, area)) RequestNextFrame("Actor"); }
        finally { Canvas.PopClip(); }
    }

    /// <summary>Samples a tween and keeps the frame loop alive only while it is moving.</summary>
    public double Sample(Tween tween, double start = 0)
    {
        var local = Seconds - start;
        if (Motion == MotionPolicy.None) return tween.At(tween.Repeats ? 0 : tween.Length);
        if (local < tween.Length && (!ReducedMotion || tween.Repeats)) RequestNextFrame("Tween");
        return tween.At(ReducedMotion && !tween.Repeats ? tween.Length : local);
    }

    public void Scroll(Rect area, ScrollState state, int contentHeight, Action<Canvas, Rect> draw)
    {
        if (area.IsEmpty) return;
        if (state.Update(area, contentHeight, Input.Events, !Input.Editing, Delta, Snapshot || ReducedMotion || Paused))
            RequestNextFrame("Smooth scroll");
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
        if (stage.AdaptiveArtwork && mode == PixelMode.Quadrants) { Artwork(area, draw, paper); return; }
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
        var layer = stage.AdaptiveArtwork && mode == PixelMode.Quadrants ? Artwork(area) : null;
        var surface = layer?.Surface ?? Surface(area.Width, area.Height);
        var pitch = layer?.Samples ?? new CellPixels(2, 4);
        var mouse = new Vector2((Input.MouseX - area.X) * pitch.Width, (Input.MouseY - area.Y) * pitch.Height);
        if (parallel) surface.ParallelShader(shader, (float)Seconds, mouse);
        else surface.Shader(shader, (float)Seconds, mouse);
        if (layer is null) surface.Present(Canvas, area.X, area.Y, Theme.Background, mode);
        else layer.Present();
        RequestNextFrame("Shader");
    }

    /// <summary>Named layers reuse buffers. Cached layers only redraw on first use, resize or invalidation.</summary>
    public Canvas Layer(string id, Action<Canvas> draw, bool cached = false, double opacity = 1)
    {
        var exists = layers.TryGetValue(id, out var layer);
        if (layer is null)
            layers.Add(id, layer = new Canvas(Canvas.Width, Canvas.Height) { Ascii = Canvas.Ascii, AsciiDecorationsOnly = Canvas.AsciiDecorationsOnly });
        if (!cached || !exists)
        {
            layer.ClearTransparent();
            draw(layer);
        }
        Canvas.Blit(layer, opacity: opacity);
        return layer;
    }
    public void InvalidateLayer(string id) => layers.Remove(id);

    /// <summary>Map a bounded 2D world onto an artwork layer. Route gestures to the
    /// controller from a control or scene; this method never consumes another pane's input.</summary>
    public void Viewport(Rect area, ViewportController camera, int width, int height, Action<Drawing2D> draw, Rgb? paper = null)
    {
        if (area.IsEmpty) return;
        camera.Configure(area, Canvas.NativeImages ? Geometry : TerminalGeometry.Blocks, width, height);
        camera.Advance(Delta.TotalSeconds, ReducedMotion || Snapshot || Paused);
        if (camera.Moving) RequestNextFrame("Viewport");
        var layer = Artwork(area, paper, still: !camera.Moving);
        var painter = new Drawing2D(layer);
        painter.Viewport(camera.View, width, height);
        draw(painter);
        layer.Present();
    }
    internal void EndScene()
    {
        regions.Clear();
        artwork.Clear();
        nextArtwork = 0;
        if (stage.AdaptiveArtwork) Quality.Reset();
        if (lifetime is null) return;
        using var ended = lifetime;
        lifetime = null;
        ended.Cancel();
    }
    internal void ResetScene()
    {
        EndScene();
        PreviousTiming = null;
        layers.Clear();
        surfaces.Clear();
        Input.Reset();
        Commands?.Reset();
        Commands = null;
        Canvas.Hotspots.Clear();
        popups.Clear();
        tip = notice = null;
    }
}
