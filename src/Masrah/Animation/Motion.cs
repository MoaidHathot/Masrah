namespace Masrah;

public static class Easing
{
    public static double Linear(double t) => t;
    public static double CubicOut(double t) => 1 - Math.Pow(1 - t, 3);
    public static double CubicInOut(double t) => Transitions.Ease(t);
    public static double SineInOut(double t) => (1 - Math.Cos(Math.PI * t)) * 0.5;
    public static double Smooth(double t) => t * t * (3 - 2 * t);
}

public static class Animate
{
    public static Tween From(double start) => new(start, start, 1, Easing.Linear);
    public static TimeSpan Seconds(this int value) => TimeSpan.FromSeconds(value);
    public static TimeSpan Milliseconds(this int value) => TimeSpan.FromMilliseconds(value);
}

/// <summary>Pure sampling: evaluating an animation at the same instant always returns the same value.</summary>
public readonly record struct Tween(double Start, double End, double Duration, Func<double, double> Curve,
    bool Reverses = false, bool Repeats = false)
{
    public Tween To(double value) => this with { End = value };
    public Tween Over(TimeSpan duration) => duration > TimeSpan.Zero ? this with { Duration = duration.TotalSeconds }
        : throw new ArgumentOutOfRangeException(nameof(duration));
    public Tween Ease(Func<double, double> curve) => this with { Curve = curve };
    public Tween PingPong() => this with { Reverses = true };
    public Tween Forever() => this with { Repeats = true };
    public double Length => Repeats ? double.PositiveInfinity : Duration * (Reverses ? 2 : 1);
    public double At(TimeSpan time) => At(time.TotalSeconds);
    public double At(double seconds)
    {
        var phase = Math.Max(0, seconds) / Duration;
        if (Repeats) phase %= Reverses ? 2 : 1;
        if (Reverses && phase > 1) phase = 2 - phase;
        return Start + (End - Start) * Curve(Math.Clamp(phase, 0, 1));
    }
}

/// <summary>Named tracks can run sequentially, concurrently or staggered. Time belongs to the caller.</summary>
public sealed class Timeline
{
    private readonly Dictionary<string, (Tween Track, double Start)> tracks = [];
    private double groupStart;
    public double Duration { get; private set; }
    public static Timeline Create() => new();
    public Timeline Then(string id, Tween track)
    {
        groupStart = Duration;
        return Together(id, track);
    }
    public Timeline Together(string id, Tween track, TimeSpan offset = default)
    {
        var start = groupStart + offset.TotalSeconds;
        if (!double.IsFinite(start) || start < 0) throw new ArgumentOutOfRangeException(nameof(offset));
        tracks.Add(id, (track, start));
        Duration = Math.Max(Duration, start + track.Length);
        return this;
    }
    public double Sample(string id, double seconds)
    {
        var (track, start) = tracks[id];
        return track.At(seconds - start);
    }
}

public sealed class Spring(double initial = 0, double stiffness = 180, double damping = 18)
{
    public double Position { get; private set; } = initial;
    public double Target { get; set; } = initial;
    public double Velocity { get; private set; }
    public bool Settled => Math.Abs(Target - Position) + Math.Abs(Velocity) < 0.0001;

    public double Step(double seconds)
    {
        var remaining = Math.Min(seconds, 0.5);
        while (remaining > 0)
        {
            var dt = Math.Min(remaining, 1.0 / 240);
            Velocity += (stiffness * (Target - Position) - damping * Velocity) * dt;
            Position += Velocity * dt;
            remaining -= dt;
        }
        if (Settled) { Position = Target; Velocity = 0; }
        return Position;
    }
}
