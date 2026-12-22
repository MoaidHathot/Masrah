using System.Collections.Concurrent;
using System.Diagnostics;

namespace Masrah;

/// <summary>Optional observation point for replay. Sensitive inputs are represented by null.</summary>
public interface IFrameObserver
{
    void BeginFrame(int width, int height, TimeSpan elapsed, bool nativeImages, bool snapshot);
    void Input(InputEvent? input);
}

/// <summary>Own a single application's input and presentation loop. Render via Stage.RenderAt on one logical owner.</summary>
public interface IStageDriver
{
    Task<int> RunAsync(Stage stage, CancellationToken cancellationToken);
}

/// <summary>Delegates terminal leasing and cleanup to the built-in console host.</summary>
public interface IConsoleStageDriver : IStageDriver { }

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
public sealed partial class Stage
{
    private readonly Frame frame;
    private readonly Dictionary<Type, Scene> scenes = [];
    private Dictionary<Type, Func<Scene>>? factories;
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
    private IStageDriver? driver;
    public DisplayOptions Display => options;
    public TimeSpan? NextWake => double.IsFinite(wakeAt) && wakeAt < TimeSpan.MaxValue.TotalSeconds ? TimeSpan.FromSeconds(wakeAt) : null;
    public Stage WithDriver(IStageDriver? target) { driver = target; return this; }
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
    public bool Live => started && frame.Capabilities.Interactive && !quit;
    public bool Animating => wantsFrame && !Paused;
    private IFrameObserver? observer;
    public IFrameObserver? Observer
    {
        get => observer;
        set
        {
            // Explicit observers also need sensitivity inherited from a region,
            // even when there is no inspector or StageTest attached.
            if (value != null && Input.Semantics == null) WithSemantics();
            observer = value;
        }
    }
    /// <summary>Runs on the owner loop after control and semantic state settle. Do not retain the frame.</summary>
    public event Action<Frame>? FrameCompleted;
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
        ArgumentNullException.ThrowIfNull(value);
        if (value.Fps is < 1 or > 240 || value.CellSize is { IsValid: false } || value.Viewport == null) throw new ArgumentOutOfRangeException(nameof(value));
        options = value;
        headless = TerminalCapabilities.Detect(value, false, false, false,
            key => key == "COLORTERM" ? "truecolor" : null) with
        { Interactive = false };
        if (ReducedMotion != value.NoMotion || value.NoMotion) Paused = value.NoMotion;
        ReducedMotion = value.NoMotion;
        Invalidate();
        return this;
    }
    public Stage WithFrameRate(int fps)
    {
        if (fps is < 1 or > 240) throw new ArgumentOutOfRangeException(nameof(fps));
        options = options with { Fps = fps };
        return this;
    }
    public Stage WithMouse(bool enabled = true) { options = options with { NoMouse = !enabled }; Invalidate(); return this; }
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
        if (factories?.ContainsKey(scene.GetType()) == true) throw new ArgumentException("Scene already registered.");
        scenes.Add(scene.GetType(), scene);
        scene.Stage = this;
        pending ??= (scene, null);
        return this;
    }
    /// <summary>Register an optional screen; construct once on first explicit navigation.</summary>
    public Stage RegisterScene<T>(Func<T> factory) where T : Scene
    {
        ArgumentNullException.ThrowIfNull(factory);
        if (scenes.ContainsKey(typeof(T))) throw new ArgumentException("Scene already registered.");
        (factories ??= []).Add(typeof(T), factory);
        return this;
    }
    private Scene Resolve(Type type)
    {
        if (scenes.TryGetValue(type, out var scene)) return scene;
        if (factories == null || !factories.TryGetValue(type, out var factory))
            throw new InvalidOperationException($"Register {type.Name} first.");
        var created = factory();
        if (created.Stage != null || created.GetType() != type) throw new InvalidOperationException($"Expected an unassigned {type.Name}.");
        created.Stage = this;
        factories.Remove(type);
        scenes.Add(type, created);
        return created;
    }
    public void NavigateTo<T>(Transition? effect = null) where T : Scene
        => NavigateTo(typeof(T), effect);
    public void NavigateTo(Type sceneType, Transition? effect = null)
    {
        var next = Resolve(sceneType);
        ResetHistory();
        pending = (next, effect);
        Invalidate();
    }
    public void Post(object message) { ArgumentNullException.ThrowIfNull(message); mailbox.Enqueue(message); Invalidate(); }
    public void Invalidate() => Interlocked.Exchange(ref invalidated, 1);
    public void Seek(TimeSpan time)
    {
        if (time < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(time));
        frame.Time = time;
        Simulation?.Reset();
        transition = null;
        if (previousTheme is not null) Theme = themes[themeIndex];
        previousTheme = null;
        Invalidate();
    }
    public void Quit() { quit = true; ResetHistory(); Invalidate(); }
    /// <summary>End a headless host on the owning loop. Cancels scene work and outstanding navigation.</summary>
    public void EndSession()
    {
        Quit();
        pending = null;
        frame.EndScene();
        var leaving = current;
        current = null;
        leaving?.Leave();
        frame.Input.Reset();
    }
    public void RequestNextFrame() => RequestFrame("Stage");
    internal void RequestFrame(string reason)
    {
        wantsFrame = true;
        if (Diagnostics.Inspecting || Diagnostics.Profiling) Diagnostics.Requested(reason);
    }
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
        if (nextFocus is { } focus) { frame.Input.Focus(focus); nextFocus = null; }
        current.Enter();
    }

    private Canvas Buffer(Canvas? c, int width, int height, bool ascii)
    {
        if (c is null || c.Width != width || c.Height != height) c = new(width, height);
        c.Ascii = ascii;
        c.AsciiDecorationsOnly = options.AsciiDecorationsOnly;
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
        Observer?.BeginFrame(width, height, elapsed, nativeImages, snapshot);
        var watching = diagnostics && Diagnostics.Inspecting || Diagnostics.Profiling;
        if (watching && Input.Semantics == null) Input.Semantics = inspectorTree ??= new();
        else if (!watching && inspectorTree != null && ReferenceEquals(Input.Semantics, inspectorTree)) Input.Semantics = null;
        var startTick = watching ? Diagnostics.BeginTiming() : 0;
        Interlocked.Exchange(ref invalidated, 0);
        wantsFrame = false;
        wakeAt = double.PositiveInfinity;
        frame.Capabilities = terminal?.Capabilities ?? headless;
        if (terminal is null) frame.PreviousTiming = null;
        frame.Reports = terminal?.Reports;
        frame.NativeProtocol = terminal?.ActiveImageProtocol;
        frame.CellSize = terminal?.Writer.ImagePixels ?? options.CellSize;
        frame.Geometry = terminal?.Geometry ?? (options.CellSize is { } pitch ? new(pitch.Width, pitch.Height) : new(10, 20));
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
            Observer?.Input(frame.Input.Sensitive && e is PasteInput or KeyInput { Key: not (ConsoleKey.Tab or ConsoleKey.Escape or ConsoleKey.Enter) } ? null : e);
            if (e is KeyInput keyboard && frame.Input.TrackKey(keyboard)) continue;
            // A Super/Hyper/Meta chord is not an unmodified single-letter shortcut.
            // Custom consumers still see its complete modifier flags.
            if (e is KeyInput extended && (extended.Flags & (KeyFlags.Super | KeyFlags.Hyper | KeyFlags.Meta)) != 0)
            { routed.Add(e); continue; }
            if (diagnostics && Diagnostics.Inspecting && e is MouseInput { Kind: MouseKind.Press } pointer)
            {
                Diagnostics.Select(frame.Canvas.HitTest(pointer.X, pointer.Y, out _));
                continue;
            }
            if (diagnostics && e is KeyInput { Key: ConsoleKey.F12, Control: false, Alt: false })
            { Diagnostics.Inspecting = !Diagnostics.Inspecting; continue; }
            if (intercept?.Invoke(e) == true) { if (watching) Diagnostics.InputRoute = "Interceptor"; continue; }
            if (e is KeyInput { Key: ConsoleKey.C, Control: true } && !frame.Input.HandlesCopy) Quit();
            else if (frame.Input.Route(e, frame.Canvas, frame.Seconds, frame.Elapsed.TotalSeconds))
            {
                if (watching) Diagnostics.InputRoute = frame.Input.LastTarget;
                frame.Commands?.Reset();
                continue;
            }
            else if (e is KeyInput stroke && frame.Commands?.Handle(stroke, frame.Input, elapsed.TotalSeconds) == true)
            { if (watching) Diagnostics.InputRoute = "Command"; continue; }
            else if (escapeQuits && e is KeyInput { Key: ConsoleKey.Escape })
            {
                if (CanGoBack) { Back(); continue; }
                if (CanLeave?.Invoke() == false) continue;
                Quit();
            }
            if (diagnostics && !frame.Input.Editing && e is KeyInput { Control: false, Alt: false } key)
            {
                if (key.Key == xrayKey) { Diagnostics.XRay = !Diagnostics.XRay; continue; }
                if (key.Key == statsKey) { Diagnostics.ShowStats = !Diagnostics.ShowStats; continue; }
            }
            if (watching) Diagnostics.InputRoute = current?.GetType().Name ?? "Draw";
            current?.OnInput(e);
            routed.Add(e);
        }
        if (watching)
        {
            Diagnostics.PendingInput = input.Count;
            Diagnostics.CoalescedInput = terminal?.Input.Coalesced ?? 0;
            Diagnostics.InputTime = Stopwatch.GetElapsedTime(startTick);
            Diagnostics.PreviousPresentation = frame.PreviousTiming;
        }
        Messages.Clear();
        while (Messages.Count < 256 && mailbox.TryDequeue(out var message))
        {
            Messages.Add(message);
            current?.OnMessage(message);
        }
        if (!mailbox.IsEmpty) Invalidate();
        SwitchScene(width, height, ascii);
        if (update != null && !Paused && !snapshot)
        {
            if (Simulation == null) update(frame.Delta);
            else Simulation.Advance(frame.Delta, update);
            RequestNextFrame();
        }
        if (previousTheme is not null)
        {
            var p = Paused || snapshot ? 1 : Math.Clamp((frame.Seconds - themeStart) / 0.55, 0, 1);
            Theme = p >= 1 ? themes[themeIndex] : Theme.Blend(previousTheme, themes[themeIndex], Easing.Smooth(p));
            if (p >= 1) previousTheme = null;
            else RequestNextFrame();
        }
        if (transition is not null && (Paused || snapshot || outgoing!.Width != width || outgoing.Height != height ||
            frame.Seconds - transitionStart >= transition.Duration.TotalSeconds)) transition = null;
        var beforeDraw = watching ? Stopwatch.GetTimestamp() : 0;
        frame.Begin(width, height, ascii, nativeImages && transition is null, routed);
        if (current is not null) current.Draw(frame);
        else if (draw is not null) draw(frame);
        else throw new InvalidOperationException("Provide a drawing callback or add a scene.");
        frame.DrawOverlays();
        overlay?.Invoke(frame);
        frame.FinishArtwork();
        if (frame.Input.Finish()) Invalidate();
        frame.Semantics?.Complete(frame.Input.Focused, frame.Input.Modal);
        if (watching) Diagnostics.Measure(startTick, beforeDraw);
        FrameCompleted?.Invoke(frame);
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

    public Task<int> RunAsync(CancellationToken cancellationToken = default) => driver == null ? RunHosted(0, cancellationToken) : RunDriver(driver, cancellationToken);
    public Task<int> RunConsoleAsync(CancellationToken cancellationToken = default) => RunHosted(0, cancellationToken);
    private async Task<int> RunDriver(IStageDriver target, CancellationToken token)
    {
        if (started) throw new InvalidOperationException("Create a new stage for each live session.");
        if (target is IConsoleStageDriver) return await target.RunAsync(this, token).ConfigureAwait(false);
        started = true;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        if (duration.HasValue) timeout.CancelAfter(duration.Value);
        try { return await target.RunAsync(this, timeout.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested) { return token.IsCancellationRequested ? 130 : 0; }
        finally { EndSession(); }
    }

    /// <summary>Keyboard-driven CLI region in the normal terminal buffer. Redirects produce one escape-free snapshot.</summary>
    public Task<int> RunInlineAsync(int rows, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        return RunHosted(rows, cancellationToken);
    }

    private async Task<int> RunHosted(int inlineRows, CancellationToken cancellationToken)
    {
        if (started) throw new InvalidOperationException("Create a new stage for each live session.");
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; lifetime.Cancel(); };
        started = true;
        Console.CancelKeyPress += cancel;
        try
        {
            if (inlineRows > 0 && TerminalCapabilities.Detect(options) is { Interactive: true } capsInline)
                return await InlineLoop(inlineRows, capsInline, lifetime.Token).ConfigureAwait(false);
            using var terminal = inlineRows == 0 ? Terminal.TryOpen(options) : null;
            if (terminal is null)
            {
                var caps = TerminalCapabilities.Detect(options);
                var canvas = Step(100, inlineRows > 0 ? Math.Min(inlineRows, 160) : 30, last, Array.Empty<InputEvent>(), caps.Ascii, false, true, null);
                var snapshot = new AnsiWriter(inlineRows > 0 ? ColorMode.None : caps.Colors).Snapshot(canvas);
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
            ResetHistory();
            frame.EndScene();
            current?.Leave();
            current = null;
        }
    }

    private async Task<int> InlineLoop(int rows, TerminalCapabilities caps, CancellationToken token)
    {
        Terminal.Acquire();
        try
        {
            if (!TerminalSession.TryOpen(false, false, out var session)) throw new IOException("Could not enable terminal output.");
            using var active = session;
            headless = caps;
            ReducedMotion = caps.ReducedMotion;
            if (ReducedMotion) Paused = true;
            var writer = new InlineWriter(caps.Colors);
            var input = new TerminalInput(new());
            var clock = Stopwatch.StartNew();
            var pacer = new FramePacer(options.Fps);
            var start = last;
            (int Width, int Height) size = default;
            try
            {
                while (!quit && !token.IsCancellationRequested && (duration is null || clock.Elapsed < duration))
                {
                    var now = clock.Elapsed;
                    input.Pump(now.TotalSeconds);
                    events.Clear();
                    while (input.TryRead(out var e)) events.Add(e);
                    var next = TerminalSession.Size(options.Viewport);
                    if (size != next || events.Count != 0 || NeedsRedraw || (start + now).TotalSeconds >= wakeAt ||
                        wantsFrame && !Paused && pacer.IsDue(now.TotalSeconds))
                    {
                        size = next;
                        var result = Step(size.Width, Math.Min(rows, size.Height), start + now, events, caps.Ascii, false, false, null);
                        Console.Write(writer.Render(result));
                        pacer.Presented(clock.Elapsed.TotalSeconds);
                    }
                    await Task.Delay(pacer.PollDelay(clock.Elapsed.TotalSeconds, wantsFrame && !Paused), token).ConfigureAwait(false);
                }
                return token.IsCancellationRequested ? 130 : 0;
            }
            finally { Console.Write(writer.Finish()); }
        }
        finally { Terminal.Release(); }
    }

    private async Task<int> RunLoopAsync(Terminal terminal, CancellationToken token)
    {
        ReducedMotion = terminal.Capabilities.ReducedMotion;
        if (ReducedMotion) Paused = true;
        var active = options;
        var pacer = new FramePacer(options.Fps);
        using var timer = FrameTimer.TryCreate();
        var clock = Stopwatch.StartNew();
        var start = last;
        Invalidate();
        while (!quit && !token.IsCancellationRequested && (duration is null || clock.Elapsed < duration))
        {
            var now = clock.Elapsed;
            var priorSize = terminal.Size;
            var dirty = terminal.Poll(now.TotalSeconds);
            if (!ReferenceEquals(active, options))
            {
                dirty |= terminal.Reconfigure(options, now.TotalSeconds);
                if (active.Fps != options.Fps) pacer = new FramePacer(options.Fps);
                ReducedMotion = terminal.Capabilities.ReducedMotion;
                if (ReducedMotion) Paused = true;
                active = options;
            }
            events.Clear();
            // A pointer event belongs to the last presented layout, never to an
            // unpainted resize or the previous mouse mode. Keep keyboard order.
            bool ignorePointer = active.NoMouse || priorSize != terminal.Size;
            if (ignorePointer) frame.Input.CancelPointer();
            while (terminal.Input.TryRead(out var input))
                if (!ignorePointer || input is not MouseInput) events.Add(input);
            if (dirty || events.Count != 0 || Volatile.Read(ref invalidated) != 0 || (now + start).TotalSeconds >= wakeAt
                || wantsFrame && !Paused && pacer.IsDue(now.TotalSeconds))
            {
                var (width, height) = terminal.Size;
                var startedAt = Stopwatch.GetTimestamp();
                var result = Step(width, height, start + now, events, terminal.Capabilities.Ascii, terminal.NativeImages, false, terminal);
                if (quit) break;
                frame.PreviousTiming = terminal.PresentTimed(result, startedAt);
                Diagnostics.FirstFrame ??= clock.Elapsed;
                if (events.Count != 0) Diagnostics.LastInputToPresent = clock.Elapsed - now;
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
