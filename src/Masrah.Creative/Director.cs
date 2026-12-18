using System.Numerics;

namespace Masrah.Creative;

/// <summary>Single-use cue sheet. Update from Draw using the animation clock. Branches are chosen at playback.</summary>
public sealed class Director
{
    private sealed record Cue(double Duration, Action<double> Sample, bool Wait = false);
    private readonly List<Cue> cues = [];
    private int index;
    private double? start;
    private bool resume;
    public string? SceneName { get; private set; }
    public string? Subtitle { get; private set; }
    public bool Waiting => index < cues.Count && cues[index].Wait;
    public bool Finished => index >= cues.Count;
    public static Director Create() => new();
    public Director Then(Action action) => During(TimeSpan.Zero, _ => action());
    public Director During(TimeSpan duration, params Action<double>[] synchronizedTracks)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero);
        cues.Add(new(duration.TotalSeconds, p => { foreach (var track in synchronizedTracks) track(p); }));
        return this;
    }
    public Director Wait(TimeSpan duration) => During(duration);
    public Director Show(string name) => Then(() => SceneName = name);
    public Director Caption(string? text) => Then(() => Subtitle = text);
    public Director TransitionTo<T>(Stage stage, Transition transition) where T : Scene => Then(() => stage.NavigateTo<T>(transition));
    public Director Branch(Func<bool> predicate, Action yes, Action no) => Then(() => { if (predicate()) yes(); else no(); });
    public Director MoveCameraTo(Camera2D camera, Vector2 target, TimeSpan duration)
    {
        var origin = default(Vector2);
        return Then(() => origin = camera.Position).During(duration, p => camera.Position = Vector2.Lerp(origin, target, (float)Easing.Smooth(p)));
    }
    public Director WaitForInput() { cues.Add(new(0, _ => { }, true)); return this; }
    public void Continue() { if (Waiting) resume = true; }
    public void Play(Frame frame)
    {
        var now = frame.Seconds;
        start ??= now;
        while (!Finished)
        {
            var cue = cues[index];
            if (cue.Wait)
            {
                if (!resume) return;
                resume = false;
                start = now;
            }
            var progress = cue.Duration == 0 || frame.ReducedMotion ? 1 : Math.Clamp((now - start.Value) / cue.Duration, 0, 1);
            cue.Sample(progress);
            if (progress < 1) { frame.RequestNextFrame(); return; }
            start += cue.Duration;
            index++;
        }
    }
}
