namespace Masrah;

public readonly record struct ControlState(bool Focused, bool Hovered, bool Activated);

/// <summary>Coordinates refer to the last completed draw. Index is the hit region's payload.</summary>
public readonly record struct ControlContext(Rect Area, int Index, double Seconds, bool Ascii, bool Hit);

/// <summary>Optional behavior for a focusable region. Return true to consume an event.</summary>
public interface IControlInput
{
    bool Editing => false;
    bool CapturesInput => false;
    bool Handle(InputEvent input, ControlContext context);
}

public sealed class FrameInput
{
    private readonly record struct Target(string Id, Rect Area, IControlInput? Handler);
    private readonly List<Target> controls = [];
    private readonly Dictionary<string, int> positions = new(StringComparer.Ordinal);
    private readonly HashSet<string> activated = new(StringComparer.Ordinal);
    private string? restoreFocus;
    private string? captured;
    private bool drawing, focusChanged;

    /// <summary>Events left for the scene after interception and control routing.</summary>
    public IReadOnlyList<InputEvent> Events { get; private set; } = Array.Empty<InputEvent>();
    public string? Focused { get; private set; }
    public string? Hovered { get; private set; }
    public int MouseX { get; private set; } = -1;
    public int MouseY { get; private set; } = -1;
    public bool Editing { get; private set; }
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
        controls.Add(new(id, area, handler));
        if (handler?.CapturesInput == true) Capture(id);
        Focused ??= id;
        if (id == Focused) Editing = handler?.Editing == true;
        return new(Focused == id, Hovered == id, Activated(id));
    }

    private int Find(string? id) => id is null ? -1 : positions.GetValueOrDefault(id, -1);

    private void Capture(string id)
    {
        if (captured == id) return;
        if (captured is null) restoreFocus = Focused;
        captured = Focused = id;
    }

    private void Release()
    {
        Focused = restoreFocus;
        captured = restoreFocus = null;
    }

    internal void Reset()
    {
        controls.Clear();
        positions.Clear();
        activated.Clear();
        captured = restoreFocus = Focused = Hovered = null;
        Editing = false;
    }

    internal void Start() => activated.Clear();

    // Dispatch in arrival order. A click/Tab can change the destination of later keys
    // in the very same terminal read (including inspector and scene shortcuts).
    internal bool Route(InputEvent input, Canvas canvas, double seconds)
    {
        var index = -1;
        var click = input is MouseInput { Kind: MouseKind.Press, Button: 0 };
        if (input is MouseInput m)
        {
            (MouseX, MouseY) = (m.X, m.Y);
            Hovered = canvas.HitTest(m.X, m.Y, out index);
        }
        var modal = captured is not null;
        var id = modal || input is not MouseInput ? Focused : Hovered;
        var n = Find(id);
        if (!modal && input is KeyInput { Key: ConsoleKey.Tab } tab && controls.Count > 0)
        {
            for (var i = 0; i < controls.Count; i++)
            {
                n = tab.Shift ? (n <= 0 ? controls.Count - 1 : n - 1) : (n + 1) % controls.Count;
                if (controls[n].Handler is Control { CanFocus: false }) continue;
                Focus(controls[n].Id);
                break;
            }
            return true;
        }
        if (n < 0)
        {
            if (click && id is not null) activated.Add(id);
            return false;
        }

        var target = controls[n];
        if (target.Handler is Control { CanFocus: false }) return modal;
        if (click && !modal) Focus(target.Id);
        var handled = target.Handler?.Handle(input, new(target.Area, index, seconds, canvas.Ascii,
            input is MouseInput && Hovered == target.Id)) == true;
        if (target.Handler?.CapturesInput == true) Capture(target.Id);
        else if (modal)
        {
            Release();
            var restored = Find(Focused);
            Editing = restored >= 0 && controls[restored].Handler?.Editing == true;
        }
        if (handled || modal) return true;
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
        focusChanged = false;
        controls.Clear();
        positions.Clear();
    }

    internal bool Finish()
    {
        drawing = false;
        if (controls.Count == 0 && Focused is null) return false;
        var before = Focused;
        var index = Find(Focused);
        if (captured is not null && (index < 0 || controls[index].Handler?.CapturesInput != true))
        {
            Release();
            index = Find(Focused);
        }
        if (index < 0 && controls.Count > 0) index = 0;
        Focused = index < 0 ? null : controls[index].Id;
        Editing = index >= 0 && controls[index].Handler?.Editing == true;
        return focusChanged || before != Focused;
    }
}
