namespace Masrah;

/// <summary>Work for a completed console frame. Draw includes input, update and composition;
/// Write includes synchronous output backpressure. The frame pacer's wait is excluded.</summary>
public readonly record struct FrameTiming(TimeSpan Draw, TimeSpan Encode, TimeSpan Write, RenderStats Output)
{
    public TimeSpan Total => Draw + Encode + Write;
}

/// <summary>Adjust a discrete level from zero (cheapest) to a maximum (most detailed).
/// Feed one sample per animated frame, excluding pauses, idle time and unrelated overlays.</summary>
public sealed class AdaptiveQuality
{
    private readonly int maximum, fps;
    private double load, spare, cooldown, trial, retry;
    private int pressure;

    public AdaptiveQuality(int maximum, int initial, int targetFps)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximum);
        if (initial < 0 || initial > maximum) throw new ArgumentOutOfRangeException(nameof(initial));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetFps);
        this.maximum = maximum;
        Level = initial;
        fps = targetFps;
    }

    public int Level { get; private set; }

    /// <summary>Pass the previous frame's work (including output) and the wall-clock interval
    /// between starts. Returns the level to use for the next picture.</summary>
    public int Observe(TimeSpan work, TimeSpan interval)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(work, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(interval, TimeSpan.Zero);
        // An isolated stall (GC, switching windows, first-use setup) must neither
        // force a drop nor count as seconds of headroom for the next upgrade.
        double elapsed = Math.Min(interval.TotalSeconds, 1d / fps);
        double cost = Math.Min(2, work.TotalSeconds * fps);
        bool late = interval.TotalSeconds * fps > 1.5 || cost >= .95;
        load += .16 * (cost - load);
        // Six consecutive misses, or a longer run missing more than one
        // deadline in three. Occasional late frames drain away on their own.
        pressure = Math.Clamp(pressure + (late ? 2 : -1), 0, 12);
        cooldown = Math.Max(0, cooldown - elapsed);
        trial = Math.Max(0, trial - elapsed);
        if (Level > 0 && pressure == 12)
        {
            Level--;
            load = spare = 0;
            pressure = 0;
            // Back off repeated failed upgrades across a large cost boundary
            // (for example, switching from cell diffs to a whole bitmap).
            retry = trial > 0 ? Math.Clamp(retry * 2, 6, 60) : 6;
            cooldown = retry;
            trial = 0;
        }
        else if (Level < maximum)
        {
            // Raising resolution can more than double the number of samples.
            // Require sustained spare capacity, especially after a failed climb.
            spare = cooldown == 0 && pressure <= 2 && load < .52 ? spare + elapsed : 0;
            if (spare >= 2)
            {
                Level++;
                spare = load = 0;
                trial = 2;
            }
        }
        return Level;
    }
}
