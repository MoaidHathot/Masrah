namespace Masrah;

public enum ScrollReflow { Clamp, Relative, PinEnd }

/// <summary>Reusable viewport position. Set Focused for the pane that owns keyboard scrolling.</summary>
public sealed class ScrollState
{
    public int Offset { get; set; }
    public int Maximum { get; private set; }
    public bool Focused { get; set; } = true;
    public ScrollReflow Reflow { get; set; }
    public int PageOverlap { get; set; }

    public void Resize(int contentHeight, int visibleRows)
    {
        var old = Maximum;
        Maximum = Math.Max(0, Math.Max(0, contentHeight) - Math.Max(0, visibleRows));
        Offset = Reflow switch
        {
            ScrollReflow.PinEnd when Offset >= old => Maximum,
            ScrollReflow.Relative when old > 0 => (int)Math.Round(Math.Clamp((double)Offset / old, 0, 1) * Maximum),
            _ => Math.Clamp(Offset, 0, Maximum)
        };
    }

    internal void Update(Rect area, int height, IReadOnlyList<InputEvent> events, bool keyboard)
    {
        Resize(height, area.Height);
        var page = Math.Max(1, Math.Max(0, area.Height) - Math.Max(0, PageOverlap));
        for (var i = 0; i < events.Count; i++)
        {
            var delta = events[i] switch
            {
                MouseInput { Kind: MouseKind.WheelUp } m when area.Contains(m.X, m.Y) => -3,
                MouseInput { Kind: MouseKind.WheelDown } m when area.Contains(m.X, m.Y) => 3,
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
            Offset = (int)Math.Clamp((long)Offset + delta, 0, Maximum);
        }
    }
}
