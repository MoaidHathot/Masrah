namespace Masrah;

public enum MotionPolicy { Full, InteractionOnly, Reduced, None }

/// <summary>A bounded accumulator for simulation, independent of render cadence.</summary>
public sealed class FixedClock
{
    private readonly int limit;
    private double phase;
    public TimeSpan Interval { get; }
    public int Frequency { get; }
    public long Steps { get; private set; }
    public long Dropped { get; private set; }
    public double Interpolation => phase;
    public FixedClock(int frequency, int maxSteps = 8)
    {
        if (frequency is < 1 or > 10000) throw new ArgumentOutOfRangeException(nameof(frequency));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSteps);
        Frequency = frequency;
        limit = maxSteps;
        Interval = TimeSpan.FromSeconds(1d / frequency);
    }
    public void Reset() { phase = 0; Steps = Dropped = 0; }
    public void Advance(TimeSpan delta, Action<TimeSpan> update)
    {
        if (delta < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(delta));
        phase += delta.Ticks * (double)Frequency / TimeSpan.TicksPerSecond;
        var due = (long)(phase + 1e-10);
        phase = Math.Max(0, phase - due);
        Dropped += Math.Max(0, due - limit);
        for (var i = 0; i < Math.Min(due, limit); i++) { update(Interval); Steps++; }
    }
}

public sealed partial class Stage
{
    private Action<TimeSpan>? update;
    public FixedClock? Simulation { get; private set; }
    public MotionPolicy Motion { get; private set; }
    public Stage WithMotion(MotionPolicy policy) { Motion = policy; Invalidate(); return this; }
    public Stage WithFixedUpdate(int frequency, int maxSteps = 8) { Simulation = new(frequency, maxSteps); return this; }
    public Stage Update(Action<TimeSpan> callback) { update = callback; return this; }
}

public sealed partial class Frame
{
    public MotionPolicy Motion => stage.ReducedMotion ? MotionPolicy.None : stage.Motion;
    public double Interpolation => stage.Simulation?.Interpolation ?? 0;
}

/// <summary>Retargetable rectangle motion. Keep one instance per shared element or list item.</summary>
public sealed class LayoutMotion(TimeSpan duration, TimeSpan delay = default)
{
    private Rect from, to;
    private double start;
    private bool initialized;
    public void Reset() => initialized = false;
    public Rect Sample(Frame f, Rect target, Rect? entrance = null)
    {
        if (f.Paused || f.Motion >= MotionPolicy.Reduced || f.Snapshot || duration <= TimeSpan.Zero)
        { initialized = true; from = to = target; return target; }
        if (!initialized)
        {
            to = target;
            from = entrance ?? target;
            initialized = true;
            start = f.Seconds + delay.TotalSeconds;
        }
        if (target != to)
        {
            from = At(f.Seconds);
            to = target;
            start = f.Seconds + delay.TotalSeconds;
        }
        if (from != to && f.Seconds < start + duration.TotalSeconds) f.RequestNextFrame();
        return At(f.Seconds);
    }
    private Rect At(double time)
    {
        var p = Easing.Smooth(Math.Clamp((time - start) / duration.TotalSeconds, 0, 1));
        int Mix(int a, int b) => (int)Math.Round(a + (b - a) * p);
        return new(Mix(from.X, to.X), Mix(from.Y, to.Y), Mix(from.Width, to.Width), Mix(from.Height, to.Height));
    }
}

/// <summary>Use a persistent wrapper per item. Keep drawing during exit; content is skipped once the bounds collapse.</summary>
public sealed class AnimatedLayout(IWidget content, TimeSpan duration, TimeSpan delay = default) : IWidget
{
    private readonly LayoutMotion motion = new(duration, delay);
    public int Width => content.Width;
    public int Height => content.Height;
    public bool Visible { get; set; } = true;
    public Rect? Origin { get; set; }
    public Rect Bounds { get; private set; }
    public void Draw(Frame frame, Rect area)
    {
        var collapsed = Origin ?? area.Center(0, 0);
        Bounds = motion.Sample(frame, Visible ? area : collapsed, collapsed);
        if (Visible || Bounds != collapsed) frame.Widget(content, Bounds);
    }
}

public static class WidgetMotion
{
    public static AnimatedLayout AnimateLayout(this IWidget widget, TimeSpan duration, TimeSpan delay = default) => new(widget, duration, delay);
}
