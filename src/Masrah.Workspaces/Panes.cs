namespace Masrah.Workspaces;

public enum Edge { Left, Right, Top, Bottom }

public sealed class SplitPane(string id, Edge edge, int size, IWidget side, IWidget? body = null) : Control(id)
{
    private bool horizontal => edge is Edge.Left or Edge.Right;
    private bool reversed => edge is Edge.Bottom or Edge.Right;
    public override int Width => horizontal ? Size + 1 + (body?.Width ?? 0) : side.Width;
    public override int Height => !horizontal ? Size + 1 + (body?.Height ?? 0) : side.Height;
    public int Size { get; set; } = size;
    public int Minimum { get; init; } = 1;
    public int Reserve { get; init; } = 1;
    public int HideBelow { get; init; }
    public bool Resizable { get; init; } = true;
    public bool Collapsible { get; init; } = true;
    public bool Collapsed { get; set; }
    public override bool CapturesPointer => true;
    private Rect bounds;
    private int Max => Math.Max(0, (horizontal ? bounds.Width : bounds.Height) - Math.Max(0, Reserve) - (Resizable || Collapsible ? 1 : 0));
    private int Limited(int value) => Math.Clamp(value, Math.Clamp(Minimum, 0, Max), Max);
    private void Change(int value)
    {
        if (!Resizable) return;
        Collapsed = Collapsible && value <= 0;
        if (!Collapsed) Size = Limited(value);
    }
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (input is MouseInput { Kind: MouseKind.Move or MouseKind.Release, Button: 0 } m)
        {
            Change(edge switch
            {
                Edge.Left => m.X - bounds.X,
                Edge.Top => m.Y - bounds.Y,
                Edge.Right => bounds.Right - m.X - 1,
                _ => bounds.Bottom - m.Y - 1
            });
            return true;
        }
        if (input is KeyInput k)
        {
            if (k.Key == ConsoleKey.Enter && Collapsible) { Collapsed = !Collapsed; return true; }
            var direction = k.Key switch
            {
                ConsoleKey.LeftArrow when horizontal => -1,
                ConsoleKey.RightArrow when horizontal => 1,
                ConsoleKey.UpArrow when !horizontal => -1,
                ConsoleKey.DownArrow when !horizontal => 1,
                _ => 0
            };
            if (direction == 0 || !Resizable) return false;
            Change((Collapsed ? 0 : Limited(Size)) + direction * (reversed ? -1 : 1) * (k.Shift ? 5 : 1));
            return true;
        }
        return Click(input);
    }
    public Rect Arrange(Frame f, Rect area)
    {
        bounds = area;
        if (area.IsEmpty || area.Width < HideBelow) return area;
        var grip = Resizable || Collapsible ? 1 : 0;
        var length = horizontal ? area.Width : area.Height;
        var extent = Collapsed ? 0 : Limited(Size);
        var cut = reversed ? length - extent - grip : extent;
        var pane = Slice(area, reversed ? length - extent : 0, extent);
        var divider = Slice(area, cut, grip);
        f.Widget(side, pane);
        if (grip != 0)
        {
            var state = Register(f, divider);
            var color = state.Focused || state.Hovered ? f.Theme.Primary : f.Theme.Muted;
            f.Canvas.Fill(divider.X, divider.Y, divider.Width, divider.Height, f.Theme.Panel,
                horizontal ? f.Canvas.Ascii ? '|' : '│' : f.Canvas.Ascii ? '-' : '─', color);
            if (Collapsible && f.Input.Drag(Id).DoubleClicked) { Collapsed = !Collapsed; f.Wake(); }
        }
        return Slice(area, reversed ? 0 : extent + grip, length - extent - grip);
    }
    private Rect Slice(Rect area, int start, int n) => horizontal ? new(area.X + start, area.Y, n, area.Height) : area.Row(start, n);
    public override void Draw(Frame frame, Rect area)
    {
        var center = Arrange(frame, area);
        if (body != null) frame.Widget(body, center);
    }
}

public sealed class Dock : IWidget
{
    private readonly List<SplitPane> panes = [];
    private IWidget? center;
    public int Width { get; init; } = 100;
    public int Height { get; init; } = 32;
    public static Dock Create() => new();
    public Dock Add(SplitPane pane) { panes.Add(pane); return this; }
    public Dock Top(IWidget widget) => Add(new("top", Edge.Top, widget.Height, widget) { Resizable = false, Collapsible = false, Reserve = 0 });
    public Dock Bottom(IWidget widget) => Add(new("bottom", Edge.Bottom, widget.Height, widget) { Resizable = false, Collapsible = false, Reserve = 0 });
    public Dock Left(IWidget widget, int width, string id = "left") => Add(new(id, Edge.Left, width, widget));
    public Dock Right(IWidget widget, int width, string id = "right") => Add(new(id, Edge.Right, width, widget));
    public Dock Fill(IWidget widget) { center = widget; return this; }
    public void Draw(Frame frame, Rect area)
    {
        foreach (var pane in panes) area = pane.Arrange(frame, area);
        if (center != null) frame.Widget(center, area);
    }
}

public sealed class FloatingWindow(string id, string title, Rect initial, IWidget content) : IWidget
{
    public Rect Bounds { get; set; } = initial;
    public int Width => Bounds.Width;
    public int Height => Bounds.Height;
    public void Draw(Frame f, Rect area)
    {
        var move = f.Input.Drag(id);
        var resize = f.Input.Drag(id + ".size");
        var w = Math.Clamp(Bounds.Width + resize.DeltaX, Math.Min(area.Width, 8), area.Width);
        var h = Math.Clamp(Bounds.Height + resize.DeltaY, Math.Min(area.Height, 3), area.Height);
        Bounds = new(Math.Clamp(Bounds.X + move.DeltaX, 0, area.Width - w), Math.Clamp(Bounds.Y + move.DeltaY, 0, area.Height - h), w, h);
        var window = Bounds with { X = Bounds.X + area.X, Y = Bounds.Y + area.Y };
        var body = f.Panel(window, title, f.Input.Focused == id);
        f.Draggable(id, window.Row(0));
        f.Draggable(id + ".size", new(window.Right - 1, window.Bottom - 1, 1, 1));
        f.Widget(content, body);
    }
}
