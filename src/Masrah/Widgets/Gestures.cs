namespace Masrah;

/// <summary>Cell coordinates. DropTarget is the physical hit even during pointer capture.</summary>
public readonly record struct DragState(bool Pressed, bool Dragging, bool Released, bool DoubleClicked,
    int StartX, int StartY, int X, int Y, int DeltaX, int DeltaY, string? DropTarget, int DropIndex)
{
    public Rect Selection => new(Math.Min(X, StartX), Math.Min(Y, StartY), Math.Abs(X - StartX) + 1, Math.Abs(Y - StartY) + 1);
    public int ClickCount { get; init; }
    public bool TripleClicked => ClickCount == 3;
    public bool BeyondThreshold(int cells) => Math.Max(Math.Abs(X - StartX), Math.Abs(Y - StartY)) >= cells;
}

public sealed partial class FrameInput
{
    private string? pointer, lastClick, released;
    private int startX, startY, previousX, previousY, lastX, lastY, dropIndex;
    private double lastClickTime = double.NegativeInfinity;
    private bool down, twice;
    private int clickCount;
    private DragState endDrag;
    private FocusGroup group;
    private readonly record struct FocusGroup(string? Name, bool Trap, bool Spatial, int Order);

    public string? PointerOwner => pointer;
    public string? FocusedGroup => Find(Focused) is var i && i >= 0 ? controls[i].Group.Name : null;
    public string? Modal => captured;
    public bool FocusGroupFirst(string name)
    {
        foreach (var target in controls)
            if (target.Group.Name == name && target.Handler is not Control { CanFocus: false })
            {
                Focus(target.Id);
                return Focused == target.Id;
            }
        return false;
    }

    /// <summary>Applies to controls registered within the using block. IDs remain scene-wide.</summary>
    public FocusScope Scope(string name, bool trap = false, bool spatial = false, int tabOrder = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new FocusScope(this, name, trap, spatial, tabOrder);
    }

    public readonly ref struct FocusScope
    {
        private readonly FrameInput owner;
        private readonly FocusGroup old;
        internal FocusScope(FrameInput input, string name, bool trap, bool spatial, int order)
        {
            owner = input;
            old = owner.group;
            owner.group = new(name, trap, spatial, order);
        }
        public void Dispose() => owner.group = old;
    }

    private void Tab(int index, bool reverse)
    {
        var current = index < 0 ? default : controls[index].Group;
        var best = -1;
        (bool Wrap, long Order, int Index) rank = default;
        for (var i = 0; i < controls.Count; i++)
        {
            var t = controls[i];
            if (t.Handler is Control { CanFocus: false } || current.Trap && current.Name != t.Group.Name) continue;
            var before = (t.Group.Order, i).CompareTo((current.Order, index));
            var next = (index >= 0 && (reverse ? before >= 0 : before <= 0),
                reverse ? -(long)t.Group.Order : t.Group.Order, reverse ? -i : i);
            if (best >= 0 && rank.CompareTo(next) <= 0) continue;
            best = i;
            rank = next;
        }
        if (best >= 0) Focus(controls[best].Id);
    }

    private bool Spatial(Target from, ConsoleKey key)
    {
        var (dx, dy) = key switch
        {
            ConsoleKey.UpArrow => (0, -1),
            ConsoleKey.DownArrow => (0, 1),
            ConsoleKey.LeftArrow => (-1, 0),
            ConsoleKey.RightArrow => (1, 0),
            _ => (0, 0)
        };
        if (dx == 0 && dy == 0) return false;
        string? nearest = null;
        var distance = long.MaxValue;
        foreach (var t in controls)
        {
            if (t.Group.Name != from.Group.Name || t.Handler is Control { CanFocus: false }) continue;
            var x = 2L * (t.Area.X - from.Area.X) + t.Area.Width - from.Area.Width;
            var y = 2L * (t.Area.Y - from.Area.Y) + t.Area.Height - from.Area.Height;
            var ahead = x * dx + y * dy;
            var score = ahead + 3 * Math.Abs(y * dx - x * dy);
            if (ahead <= 0 || score >= distance) continue;
            nearest = t.Id;
            distance = score;
        }
        if (nearest is null) return false;
        Focus(nearest);
        return true;
    }

    public DragState Drag(string id) => pointer == id ? Motion(false) : released == id ? endDrag : default;
    private DragState Motion(bool ended) => new(down, !ended, ended, twice, startX, startY,
        MouseX, MouseY, MouseX - previousX, MouseY - previousY, Hovered, dropIndex) { ClickCount = clickCount };

    private void Track(MouseInput mouse, int hit, double now)
    {
        dropIndex = hit;
        if (mouse is { Kind: MouseKind.Press, Button: 0 })
        {
            pointer = captured == null || captured == Hovered ? Hovered : null;
            clickCount = pointer != null && lastClick == pointer && MouseX == lastX && MouseY == lastY && now - lastClickTime is >= 0 and <= .4
                ? clickCount % 3 + 1 : 1;
            twice = clickCount == 2;
            lastClick = pointer;
            lastClickTime = now;
            previousX = startX = lastX = MouseX;
            previousY = startY = lastY = MouseY;
            down = true;
        }
        if (pointer != null && mouse.Kind == MouseKind.Move && (MouseX != startX || MouseY != startY)) lastClick = null;
    }
}

public sealed partial class Frame
{
    public DragState Draggable(string id, Rect area)
    {
        Control(id, area);
        return Input.Drag(id);
    }
}
