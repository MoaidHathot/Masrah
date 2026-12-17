namespace Masrah;

/// <summary>Return true to request another animation frame. The stage handles pausing and clipping.</summary>
public interface IActor
{
    bool Draw(Frame frame, Rect area);
}

/// <summary>A cell sprite animated along two independently sampled tracks, relative to its viewport.</summary>
public sealed class SpriteActor : IActor
{
    private readonly Sprite[] frames;
    private readonly double rate;
    public Tween X { get; init; } = Animate.From(0);
    public Tween Y { get; init; } = Animate.From(0);
    public TimeSpan Start { get; init; }
    public double Opacity { get; init; } = 1;

    public SpriteActor(Sprite sprite) : this([sprite], 0) { }
    public SpriteActor(IEnumerable<Sprite> frames, double framesPerSecond)
    {
        this.frames = [.. frames];
        if (this.frames.Length == 0) throw new ArgumentException("At least one frame is required.", nameof(frames));
        if (!double.IsFinite(framesPerSecond) || framesPerSecond < 0) throw new ArgumentOutOfRangeException(nameof(framesPerSecond));
        rate = framesPerSecond;
    }

    public bool Draw(Frame frame, Rect area)
    {
        var t = (frame.Time - Start).TotalSeconds;
        if (t < 0) return true;
        var sprite = frames[(int)(t * rate % frames.Length)];
        sprite.Draw(frame.Canvas, area.X + (int)Math.Round(X.At(t)), area.Y + (int)Math.Round(Y.At(t)), Opacity);
        return (rate > 0 && frames.Length > 1) || (X.Start != X.End && t < X.Length) || (Y.Start != Y.End && t < Y.Length);
    }
}
