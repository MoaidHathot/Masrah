namespace Masrah;

/// <summary>Reusable viewport position. Set Focused for the pane that owns keyboard scrolling.</summary>
public sealed class ScrollState
{
    public int Offset { get; set; }
    public int Maximum { get; private set; }
    public bool Focused { get; set; } = true;

    internal void Update(Rect area, int height, IReadOnlyList<InputEvent> events, bool keyboard)
    {
        Maximum = Math.Max(0, Math.Max(0, height) - area.Height);
        Offset = Math.Clamp(Offset, 0, Maximum);
        for (var i = 0; i < events.Count; i++)
        {
            var delta = events[i] switch
            {
                MouseInput { Kind: MouseKind.WheelUp } m when area.Contains(m.X, m.Y) => -3,
                MouseInput { Kind: MouseKind.WheelDown } m when area.Contains(m.X, m.Y) => 3,
                KeyInput k when Focused && keyboard => k.Key switch
                {
                    ConsoleKey.UpArrow => -1,
                    ConsoleKey.DownArrow => 1,
                    ConsoleKey.PageUp => -area.Height,
                    ConsoleKey.PageDown => area.Height,
                    ConsoleKey.Home => -Maximum,
                    ConsoleKey.End => Maximum,
                    _ => 0
                },
                _ => 0
            };
            Offset = (int)Math.Clamp((long)Offset + delta, 0, Maximum);
        }
    }
}
