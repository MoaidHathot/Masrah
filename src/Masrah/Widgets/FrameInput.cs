namespace Masrah;

public readonly record struct ControlState(bool Focused, bool Hovered, bool Activated);

/// <summary>Coordinates refer to the last completed draw. Index is the hit region's payload.</summary>
public readonly record struct ControlContext(Rect Area, int Index, double Seconds, bool Ascii, bool Hit)
{
    public int ClickCount { get; init; }
    public bool AsciiDecorationsOnly { get; init; }
    public bool StrictAscii => Ascii && !AsciiDecorationsOnly;
}

/// <summary>Optional behavior for a focusable region. Return true to consume an event.</summary>
public interface IControlInput
{
    bool Editing => false;
    bool CapturesInput => false;
    bool CapturesPointer => false;
    bool AcceptsTab => false;
    bool HandlesCopy => false;
    bool Sensitive => false;
    bool Handle(InputEvent input, ControlContext context);
}

public sealed partial class FrameInput
{
    private readonly record struct Target(string Id, Rect Area, IControlInput? Handler, FocusGroup Group);
    private readonly List<Target> controls = [];
    private readonly Dictionary<string, int> positions = new(StringComparer.Ordinal);
    private readonly HashSet<string> activated = new(StringComparer.Ordinal);
    private string? restoreFocus;
    private string? captured;
    private readonly List<string> parents = [];
    private bool drawing, focusChanged;

    /// <summary>Events left for the scene after interception and control routing.</summary>
    public IReadOnlyList<InputEvent> Events { get; private set; } = Array.Empty<InputEvent>();
    public string? Focused { get; private set; }
    public string? Hovered { get; private set; }
    internal string? LastTarget { get; private set; }
    public int MouseX { get; private set; } = -1;
    public int MouseY { get; private set; } = -1;
    public bool Editing { get; private set; }
    internal bool HandlesCopy => Find(Focused) is var i && i >= 0 && controls[i].Handler?.HandlesCopy == true;
    public bool Activated(string id) => activated.Contains(id);
    public bool Pressed(ConsoleKey key)
    {
        for (var i = 0; i < Events.Count; i++)
            if (Events[i] is KeyInput k && k.Key == key) return true;
        return false;
    }

    public void Focus(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        if (captured is not null && id != captured) return;
        if (drawing && Focused != id && controls.Count > 0) focusChanged = true;
        Focused = id;
        var index = Find(id);
        Editing = index >= 0 && controls[index].Handler?.Editing == true;
    }

    /// <summary>Register in tab order. For custom hit geometry also call Canvas.Register with the same ID.</summary>
    public ControlState Register(string id, Rect area, IControlInput? handler = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        if (!positions.TryAdd(id, controls.Count)) throw new ArgumentException($"Duplicate control ID: {id}", nameof(id));
        controls.Add(new(id, area, handler, group));
        Semantics?.Register(id, area, handler, group: group.Name);
        if (handler?.CapturesInput == true) Capture(id);
        if (handler is not Control { CanFocus: false }) Focused ??= id;
        if (id == Focused) Editing = handler?.Editing == true;
        return new(Focused == id, Hovered == id, Activated(id));
    }

    private int Find(string? id) => id is null ? -1 : positions.GetValueOrDefault(id, -1);

    private void Capture(string id)
    {
        if (captured == id || parents.Contains(id)) return;
        if (captured is null) restoreFocus = Focused;
        else parents.Add(captured);
        pointer = released = null;
        captured = Focused = id;
        Editing = controls[positions[id]].Handler?.Editing == true;
    }

    private void Release()
    {
        if (parents.Count != 0)
        {
            captured = Focused = parents[^1];
            parents.RemoveAt(parents.Count - 1);
            return;
        }
        Focused = restoreFocus;
        captured = restoreFocus = null;
    }

    internal void Reset()
    {
        controls.Clear();
        positions.Clear();
        activated.Clear();
        captured = restoreFocus = Focused = Hovered = null;
        parents.Clear();
        heldKeys?.Clear(); keyEvents?.Clear();
        pointer = released = lastClick = null;
        group = default;
        Editing = false;
    }

    internal void CancelPointer()
    {
        pointer = released = lastClick = Hovered = null;
        MouseX = MouseY = -1;
        down = twice = false;
    }

    internal void Start()
    {
        keyEvents?.Clear();
        activated.Clear();
        released = null;
        down = twice = false;
        (previousX, previousY) = (MouseX, MouseY);
    }

    // Dispatch in arrival order. A click/Tab can change the destination of later keys
    // in the very same terminal read (including inspector and scene shortcuts).
    internal bool Route(InputEvent input, Canvas canvas, double seconds, double elapsed)
    {
        var index = -1;
        var click = input is MouseInput { Kind: MouseKind.Press, Button: 0 };
        string? dragTarget = null;
        if (input is MouseInput m)
        {
            (MouseX, MouseY) = (m.X, m.Y);
            Hovered = canvas.HitTest(m.X, m.Y, out index);
            Track(m, index, elapsed);
            if (pointer is not null && m.Kind is MouseKind.Move or MouseKind.Release)
            {
                var owner = Find(pointer);
                if (owner >= 0 && controls[owner].Handler?.CapturesPointer == true) dragTarget = pointer;
                if (m is { Kind: MouseKind.Release, Button: 0 or 3 })
                {
                    endDrag = Motion(true);
                    released = pointer;
                    pointer = null;
                }
            }
        }
        var modal = captured is not null;
        var id = modal || input is not MouseInput ? Focused : dragTarget ?? Hovered;
        LastTarget = id;
        var n = Find(id);
        if (!modal && input is KeyInput { Key: ConsoleKey.Tab } tab && controls.Count > 0 &&
            (tab.Control || tab.Shift || n < 0 || controls[n].Handler?.AcceptsTab != true))
        {
            Tab(n, tab.Shift);
            return true;
        }
        if (n < 0)
        {
            if (click && id is not null) activated.Add(id);
            return false;
        }

        var target = controls[n];
        if (!modal && input is MouseInput { Kind: MouseKind.Move or MouseKind.Release, Button: 0 }
            && dragTarget != target.Id && target.Handler?.CapturesPointer == true) return false;
        if (target.Handler is Control { CanFocus: false }) return modal;
        if (click && !modal) Focus(target.Id);
        var handled = target.Handler?.Handle(input, new(target.Area, index, seconds, canvas.Ascii,
            input is MouseInput && Hovered == target.Id) { AsciiDecorationsOnly = canvas.AsciiDecorationsOnly, ClickCount = click ? clickCount : 0 }) == true;
        if (target.Handler?.CapturesInput == true) Capture(target.Id);
        else if (modal)
        {
            Release();
            var restored = Find(Focused);
            Editing = restored >= 0 && controls[restored].Handler?.Editing == true;
        }
        if (handled || modal) return true;
        if (target.Group.Spatial && !Editing && input is KeyInput arrow && Spatial(target, arrow.Key)) return true;
        if (click || input is KeyInput { Key: ConsoleKey.Enter } ||
            !Editing && input is KeyInput { Key: ConsoleKey.Spacebar })
        {
            activated.Add(target.Id);
            return true;
        }
        return false;
    }

    internal void BeginDraw(IReadOnlyList<InputEvent> events)
    {
        Events = events;
        drawing = true;
        labels?.Clear();
        focusChanged = false;
        group = default;
        controls.Clear();
        positions.Clear();
    }

    internal bool Finish()
    {
        drawing = false;
        if (pointer != null && Find(pointer) < 0) pointer = null;
        if (controls.Count == 0 && Focused is null) return false;
        var before = Focused;
        var index = Find(Focused);
        for (var i = parents.Count - 1; i >= 0; i--)
            if (Find(parents[i]) is var p && (p < 0 || controls[p].Handler?.CapturesInput != true)) parents.RemoveAt(i);
        while (captured is not null && (index < 0 || controls[index].Handler?.CapturesInput != true))
        {
            Release();
            index = Find(Focused);
        }
        if (index < 0 || controls[index].Handler is Control { CanFocus: false })
            index = controls.FindIndex(static t => t.Handler is not Control { CanFocus: false });
        Focused = index < 0 ? null : controls[index].Id;
        Editing = index >= 0 && controls[index].Handler?.Editing == true;
        return focusChanged || before != Focused;
    }
}
