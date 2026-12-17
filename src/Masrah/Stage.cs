using System.Collections.Concurrent;
using System.Diagnostics;

namespace Masrah;

public abstract class Scene
{
    public Stage Stage { get; internal set; } = null!;
    public virtual void Enter() { }
    public virtual void Leave() { }
    public virtual void OnKey(KeyInput key) { }
    public virtual void OnInput(InputEvent input)
    {
        if (input is KeyInput key) OnKey(key);
    }
    public virtual void OnMessage(object message) { }
    public abstract void Draw(Frame frame);
    public void NavigateTo<T>(Transition? transition = null) where T : Scene => Stage.NavigateTo<T>(transition);
}

public delegate void Composite(Canvas target, Canvas from, Canvas to, double progress, Theme theme, double time);
public sealed record Transition(TimeSpan Duration, Composite Compose);

/// <summary>Single-owner event loop. Post and Invalidate are safe to call from background producers.</summary>
public sealed class Stage
{
    private readonly Frame frame;
    private readonly Dictionary<Type, Scene> scenes = [];
    private readonly ConcurrentQueue<object> mailbox = new();
    private readonly List<InputEvent> events = [];
    private readonly List<InputEvent> routed = [];
    private Action<Frame>? draw;
    private Func<InputEvent, bool>? intercept;
    private Action<Frame>? overlay;
    private Scene? current;
    private (Scene Scene, Transition? Transition)? pending;
    private Transition? transition;
    private Canvas? outgoing;
    private Canvas? composite;
    private double transitionStart;
    private Theme? previousTheme;
    private double themeStart;
    private IReadOnlyList<Theme> themes = Theme.All;
    private int themeIndex = Theme.IndexOf("Aurora");
    private bool paused;
    private double speed = 1;
    private bool wantsFrame;
    private double wakeAt = double.PositiveInfinity;
    private bool quit;
    private int invalidated = 1;
    private bool started;
    private bool escapeQuits = true;
    private bool diagnostics;
    private ConsoleKey xrayKey = ConsoleKey.X;
    private ConsoleKey statsKey = ConsoleKey.F;
    private TimeSpan last;
    private TimeSpan? duration;
    private DisplayOptions options = new(NoMouse: true);
    private TerminalCapabilities headless = new(ColorMode.TrueColor, false, false, false, false);
    internal List<object> Messages { get; } = [];

    private Stage() => frame = new Frame(this);
    public static Stage Create() => new();
    public static Task<int> RunAsync(Action<Frame> draw, CancellationToken cancellationToken = default)
        => Create().Draw(draw).RunAsync(cancellationToken);

    public Spotlight Diagnostics { get; } = new();
    public FrameInput Input => frame.Input;
    public bool ReducedMotion { get; private set; }
    public bool QuitRequested => quit;
    public bool NeedsRedraw => Volatile.Read(ref invalidated) != 0;
    public Scene? CurrentScene => current;
    public Theme Theme { get; private set; } = Themes.Aurora;
    public bool Paused
    {
        get => paused;
        set { if (value == paused) return; paused = value; Invalidate(); }
    }
    public double Speed
    {
        get => speed;
        set => speed = double.IsFinite(value) && value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    public Stage WithDisplay(DisplayOptions value)
    {
        if (value.Fps is < 1 or > 240 || value.CellSize is { IsValid: false }) throw new ArgumentOutOfRangeException(nameof(value));
        options = value;
        headless = TerminalCapabilities.Detect(value, false, false, false,
            key => key == "COLORTERM" ? "truecolor" : null) with { Interactive = false };
        ReducedMotion = value.NoMotion;
        Paused = ReducedMotion;
        return this;
    }
    public Stage WithFrameRate(int fps)
    {
        if (fps is < 1 or > 240) throw new ArgumentOutOfRangeException(nameof(fps));
        options = options with { Fps = fps };
        return this;
    }
    public Stage WithMouse(bool enabled = true) { options = options with { NoMouse = !enabled }; return this; }
    public Stage WithDuration(TimeSpan limit)
    {
        if (limit <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(limit));
        duration = limit;
        return this;
    }
    public Stage ExitOnEscape(bool enabled) { escapeQuits = enabled; return this; }
    public Stage EnableDiagnostics(bool enabled = true, ConsoleKey xray = ConsoleKey.X, ConsoleKey stats = ConsoleKey.F)
    {
        diagnostics = enabled;
        (xrayKey, statsKey) = (xray, stats);
        return this;
    }
    public Stage WithTheme(Theme theme)
    {
        Theme = theme;
        themeIndex = -1;
        for (var i = 0; i < themes.Count; i++)
            if (themes[i].Name.Equals(theme.Name, StringComparison.OrdinalIgnoreCase)) { themeIndex = i; break; }
        previousTheme = null;
        Invalidate();
        return this;
    }
    public Stage WithThemes(params Theme[] palette)
    {
        if (palette.Length == 0) throw new ArgumentException("Provide at least one theme.");
        themes = [.. palette];
        Theme = palette[0];
        previousTheme = null;
        themeIndex = 0;
        return this;
    }
    public void NextTheme()
    {
        themeIndex = (themeIndex + 1) % themes.Count;
        previousTheme = Paused || frame.Snapshot ? null : Theme;
        themeStart = frame.Seconds;
        if (previousTheme is null) Theme = themes[themeIndex];
        Invalidate();
    }

    public Stage Draw(Action<Frame> callback) { draw = callback; return this; }
    public Stage Intercept(Func<InputEvent, bool> handler) { intercept = handler; return this; }
    public Stage Overlay(Action<Frame> callback) { overlay = callback; return this; }
    public Stage AddScene<T>() where T : Scene, new() => AddScene(new T());
    public Stage AddScene(Scene scene)
    {
        if (scene.Stage is not null) throw new ArgumentException("Scene already has a stage.");
        scenes.Add(scene.GetType(), scene);
        scene.Stage = this;
        pending ??= (scene, null);
        return this;
    }
    public void NavigateTo<T>(Transition? effect = null) where T : Scene
        => NavigateTo(typeof(T), effect);
    public void NavigateTo(Type sceneType, Transition? effect = null)
    {
        if (!scenes.TryGetValue(sceneType, out var next)) throw new InvalidOperationException($"Register {sceneType.Name} first.");
        pending = (next, effect);
        Invalidate();
    }
    public void Post(object message) { ArgumentNullException.ThrowIfNull(message); mailbox.Enqueue(message); Invalidate(); }
    public void Invalidate() => Interlocked.Exchange(ref invalidated, 1);
    public void Seek(TimeSpan time)
    {
        if (time < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(time));
        frame.Time = time;
        transition = null;
        if (previousTheme is not null) Theme = themes[themeIndex];
        previousTheme = null;
        Invalidate();
    }
    public void Quit() { quit = true; Invalidate(); }
    public void RequestNextFrame() => wantsFrame = true;
    public void RedrawAfter(TimeSpan delay) => wakeAt = Math.Min(wakeAt, frame.Elapsed.TotalSeconds + delay.TotalSeconds);

    private void SwitchScene(int width, int height, bool ascii)
    {
        if (pending is not { } change) return;
        pending = null;
        transition = null;
        if (current is not null && !Paused && !frame.Snapshot && change.Transition is { } effect
            && effect.Duration > TimeSpan.Zero && frame.Canvas.Width == width && frame.Canvas.Height == height)
        {
            outgoing = Buffer(outgoing, width, height, ascii);
            outgoing.Blit(frame.Canvas);
            transition = effect;
            transitionStart = frame.Seconds;
        }
        current?.Leave();
        current = change.Scene;
        frame.ResetScene();
        current.Enter();
    }

    private static Canvas Buffer(Canvas? c, int width, int height, bool ascii)
    {
        if (c is null || c.Width != width || c.Height != height) c = new(width, height);
        c.Ascii = ascii;
        c.Clear(default);
        return c;
    }

    /// <summary>Render a headless frame, with the same inputs, transitions and clock as the live host.
    /// The returned buffer belongs to the stage and may be reused on the next call.</summary>
    public Canvas RenderAt(int width, int height, TimeSpan elapsed, IReadOnlyList<InputEvent>? input = null,
        bool nativeImages = false, bool snapshot = false)
    {
        return Step(width, height, elapsed, input ?? Array.Empty<InputEvent>(), options.Ascii, nativeImages,
            snapshot, null);
    }

    private Canvas Step(int width, int height, TimeSpan elapsed, IReadOnlyList<InputEvent> input,
        bool ascii, bool nativeImages, bool snapshot, Terminal? terminal)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (elapsed < last) throw new ArgumentOutOfRangeException(nameof(elapsed), "Time must advance monotonically.");
        Interlocked.Exchange(ref invalidated, 0);
        wantsFrame = false;
        wakeAt = double.PositiveInfinity;
        frame.Capabilities = terminal?.Capabilities ?? headless;
        frame.CellSize = terminal?.Writer.ImagePixels ?? options.CellSize;
        frame.Snapshot = snapshot;
        frame.Elapsed = elapsed;
        frame.Delta = Paused ? TimeSpan.Zero : (elapsed - last) * speed;
        frame.Time += frame.Delta;
        last = elapsed;
        SwitchScene(width, height, ascii);
        routed.Clear();
        frame.Input.Start();
        for (var i = 0; i < input.Count; i++)
        {
            var e = input[i];
            if (intercept?.Invoke(e) == true) continue;
            if (e is KeyInput { Key: ConsoleKey.C, Control: true }) Quit();
            else if (frame.Input.Route(e, frame.Canvas, frame.Seconds)) continue;
            else if (escapeQuits && e is KeyInput { Key: ConsoleKey.Escape }) Quit();
            if (diagnostics && !frame.Input.Editing && e is KeyInput { Control: false, Alt: false } key)
            {
                if (key.Key == xrayKey) { Diagnostics.XRay = !Diagnostics.XRay; continue; }
                if (key.Key == statsKey) { Diagnostics.ShowStats = !Diagnostics.ShowStats; continue; }
            }
            current?.OnInput(e);
            routed.Add(e);
        }
        Messages.Clear();
        while (Messages.Count < 256 && mailbox.TryDequeue(out var message))
        {
            Messages.Add(message);
            current?.OnMessage(message);
        }
        if (!mailbox.IsEmpty) Invalidate();
        SwitchScene(width, height, ascii);
        if (previousTheme is not null)
        {
            var p = Paused || snapshot ? 1 : Math.Clamp((frame.Seconds - themeStart) / 0.55, 0, 1);
            Theme = p >= 1 ? themes[themeIndex] : Theme.Blend(previousTheme, themes[themeIndex], Easing.Smooth(p));
            if (p >= 1) previousTheme = null;
            else RequestNextFrame();
        }
        if (transition is not null && (Paused || snapshot || outgoing!.Width != width || outgoing.Height != height ||
            frame.Seconds - transitionStart >= transition.Duration.TotalSeconds)) transition = null;
        frame.Begin(width, height, ascii, nativeImages && transition is null, routed);
        if (current is not null) current.Draw(frame);
        else if (draw is not null) draw(frame);
        else throw new InvalidOperationException("Provide a drawing callback or add a scene.");
        frame.DrawOverlays();
        overlay?.Invoke(frame);
        if (frame.Input.Finish()) Invalidate();
        var result = frame.Canvas;
        if (transition is { } active)
        {
            composite = Buffer(composite, width, height, ascii);
            active.Compose(composite, outgoing!, result, (frame.Seconds - transitionStart) / active.Duration.TotalSeconds,
                Theme, frame.Seconds);
            result = composite;
            RequestNextFrame();
        }
        if (diagnostics) result = Diagnostics.Apply(result, frame, terminal);
        return result;
    }

    public Task<int> RunAsync<T>(CancellationToken cancellationToken = default) where T : Scene
    {
        NavigateTo<T>();
        return RunAsync(cancellationToken);
    }

    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        if (started) throw new InvalidOperationException("Create a new stage for each live session.");
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; lifetime.Cancel(); };
        started = true;
        Console.CancelKeyPress += cancel;
        try
        {
            using var terminal = Terminal.TryOpen(options);
            if (terminal is null)
            {
                var caps = TerminalCapabilities.Detect(options);
                var canvas = Step(100, 30, last, Array.Empty<InputEvent>(), caps.Ascii, false, true, null);
                var snapshot = new AnsiWriter(caps.Colors).Snapshot(canvas);
                if (Console.IsOutputRedirected)
                {
                    using var stdout = Console.OpenStandardOutput();
                    stdout.Write(System.Text.Encoding.UTF8.GetBytes(snapshot));
                }
                else Console.Write(snapshot);
                return 0;
            }
            return await RunLoopAsync(terminal, lifetime.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return 130; }
        finally
        {
            Console.CancelKeyPress -= cancel;
            frame.EndScene();
            current?.Leave();
            current = null;
        }
    }

    private async Task<int> RunLoopAsync(Terminal terminal, CancellationToken token)
    {
        ReducedMotion = terminal.Capabilities.ReducedMotion;
        if (ReducedMotion) Paused = true;
        var pacer = new FramePacer(options.Fps);
        using var timer = FrameTimer.TryCreate();
        var clock = Stopwatch.StartNew();
        var start = last;
        Invalidate();
        while (!quit && !token.IsCancellationRequested && (duration is null || clock.Elapsed < duration))
        {
            var now = clock.Elapsed;
            var dirty = terminal.Poll(now.TotalSeconds);
            events.Clear();
            while (terminal.Input.TryRead(out var input)) events.Add(input);
            if (dirty || events.Count != 0 || Volatile.Read(ref invalidated) != 0 || (now + start).TotalSeconds >= wakeAt
                || wantsFrame && !Paused && pacer.IsDue(now.TotalSeconds))
            {
                var (width, height) = terminal.Size;
                var result = Step(width, height, start + now, events, terminal.Capabilities.Ascii, terminal.NativeImages, false, terminal);
                if (quit) break;
                terminal.Present(result);
                pacer.Presented(clock.Elapsed.TotalSeconds);
            }
            var animated = wantsFrame && !Paused;
            var at = clock.Elapsed.TotalSeconds;
            if (animated && timer is not null)
                await timer.WaitAsync(pacer.NextFrame - at, token).ConfigureAwait(false);
            else
                await Task.Delay(pacer.PollDelay(at, animated), token).ConfigureAwait(false);
        }
        return token.IsCancellationRequested ? 130 : 0;
    }
}
