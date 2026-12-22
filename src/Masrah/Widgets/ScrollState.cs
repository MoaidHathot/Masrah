namespace Masrah;

public enum ScrollReflow { Clamp, Relative, PinEnd, Anchor }

/// <summary>A stable logical key, position within the item, and the screen row to preserve.</summary>
public readonly record struct ContentAnchor<TKey>(TKey Key, double Fraction, int ScreenRow);

/// <summary>Reusable viewport position. Set Focused for the pane that owns keyboard scrolling.</summary>
public sealed class ScrollState
{
    public int Offset { get; set; }
    public int Maximum { get; private set; }
    public bool Focused { get; set; } = true;
    public ScrollReflow Reflow { get; set; }
    public int PageOverlap { get; set; }
    public int WheelLines { get; set; } = 3;
    /// <summary>Called after reflow to resolve a host-owned stable text or item anchor.</summary>
    public Func<int?>? ResolveAnchor { get; set; }
    public bool Smooth { get; set; }
    private double smoothed;
    private int goal, prior;
    private bool moving;
    private WheelAccumulator wheel;

    public void Resize(int contentHeight, int visibleRows)
    {
        var old = Maximum;
        Maximum = Math.Max(0, Math.Max(0, contentHeight) - Math.Max(0, visibleRows));
        Offset = Reflow switch
        {
            ScrollReflow.PinEnd when Offset >= old => Maximum,
            ScrollReflow.Relative when old > 0 => (int)Math.Round(Math.Clamp((double)Offset / old, 0, 1) * Maximum),
            ScrollReflow.Anchor when old != Maximum && ResolveAnchor?.Invoke() is int anchored => Math.Clamp(anchored, 0, Maximum),
            _ => Math.Clamp(Offset, 0, Maximum)
        };
    }

    internal bool Update(Rect area, int height, IReadOnlyList<InputEvent> events, bool keyboard, TimeSpan deltaTime, bool reduceMotion)
    {
        int old = Maximum;
        Resize(height, area.Height);
        bool animate = Smooth && !reduceMotion;
        if (!animate || prior != Offset || old != Maximum || !moving) { smoothed = goal = Offset; moving = false; }
        var page = Math.Max(1, Math.Max(0, area.Height) - Math.Max(0, PageOverlap));
        for (var i = 0; i < events.Count; i++)
        {
            var delta = events[i] switch
            {
                MouseInput { IsWheel: true } m when area.Contains(m.X, m.Y) => wheel.Consume(-m.WheelDelta, WheelLines),
                KeyInput k when Focused && keyboard && k.Kind != KeyEventKind.Release => k.Key switch
                {
                    ConsoleKey.UpArrow => -1,
                    ConsoleKey.DownArrow => 1,
                    ConsoleKey.PageUp => -page,
                    ConsoleKey.PageDown => page,
                    ConsoleKey.Home => -Maximum,
                    ConsoleKey.End => Maximum,
                    _ => 0
                },
                _ => 0
            };
            goal = (int)Math.Clamp((long)goal + delta, 0, Maximum);
            if (delta != 0 && events[i] is KeyInput { Key: ConsoleKey.Home or ConsoleKey.End }) smoothed = goal;
        }
        smoothed = animate ? goal + (smoothed - goal) * Math.Exp(-22 * Math.Min(.04, deltaTime.TotalSeconds)) : goal;
        prior = Offset = (int)Math.Round(smoothed);
        return moving = goal != Offset;
    }
}
