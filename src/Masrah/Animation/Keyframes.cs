namespace Masrah;

/// <summary>A piecewise curve. Endpoints are held unless loop is enabled.</summary>
public readonly record struct Keyframe(double Seconds, double Value, Func<double, double>? Ease = null);

public sealed class Keyframes
{
    private readonly Keyframe[] keys;
    public double Duration => keys[^1].Seconds;

    public Keyframes(params Keyframe[] frames)
    {
        if (frames.Length == 0) throw new ArgumentException("Supply at least one keyframe.");
        keys = [.. frames];
        for (var i = 0; i < keys.Length; i++)
            if (!double.IsFinite(keys[i].Seconds) || keys[i].Seconds < 0 || (i > 0 && keys[i].Seconds <= keys[i - 1].Seconds))
                throw new ArgumentException("Times must increase strictly from a non-negative start.");
    }

    public double At(double time, bool loop = false)
    {
        if (loop && time > 0 && Duration > 0) time %= Duration;
        if (time <= keys[0].Seconds) return keys[0].Value;
        for (var i = 1; i < keys.Length; i++)
        {
            var b = keys[i];
            if (time > b.Seconds) continue;
            var a = keys[i - 1];
            var t = (time - a.Seconds) / (b.Seconds - a.Seconds);
            return a.Value + (b.Value - a.Value) * (b.Ease?.Invoke(t) ?? t);
        }
        return keys[^1].Value;
    }
}
