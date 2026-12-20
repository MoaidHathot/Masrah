namespace Masrah;

internal interface IPopup
{
    void Paint(Frame frame, Rect anchor);
}

public sealed partial class Frame
{
    private readonly List<(IPopup Source, Rect Anchor)> popups = [];
    private string? tip, notice;
    private TimeSpan expires;

    internal void Popup(IPopup source, Rect area) => popups.Add((source, area));

    public void Tooltip(string id, string text)
    {
        if (id == Input.Hovered) tip = text;
    }

    public void Notify(string message, TimeSpan? duration = null)
    {
        notice = message;
        expires = Elapsed + (duration ?? TimeSpan.FromSeconds(3));
    }

    internal void DrawOverlays()
    {
        if (notice is not null && Elapsed >= expires) notice = null;
        if (notice is not null) RedrawAfter(expires - Elapsed);
        if (popups.Count != 0)
        {
            foreach (var (source, anchor) in popups)
            {
                Canvas.Hotspots.Clear();
                source.Paint(this, anchor);
            }
            popups.Clear();
        }
        else
        {
            if (notice is not null) Banner(notice, Bounds.Width, Bounds.Height - 1, Theme.Success);
            if (tip is not null) Banner(tip, Input.MouseX + 1, Input.MouseY == 0 ? 1 : Input.MouseY - 1, Theme.Accent);
        }
        tip = null;
    }

    private void Banner(string text, int x, int y, Rgb paper)
    {
        var w = Math.Min(Bounds.Width, DisplayText.Width(text) + 2);
        var area = new Rect(Math.Min(x, Bounds.Width - w), Math.Min(y, Bounds.Height - 1), w, 1);
        Canvas.Occlude(area);
        Canvas.Fill(area, paper);
        Text(area.Inset(1, 0), text, Theme.Background, CellStyle.Bold);
    }
}

/// <summary>Modal prompt. Draw each frame, including when closed, and open on demand.</summary>
public sealed class Dialog(string id, string title, string message) : Control(id), IPopup
{
    private bool accept;
    public bool IsOpen { get; private set; }
    public bool? Result { get; private set; }
    public string Message { get; set; } = message;
    public string ConfirmLabel { get; set; } = "OK";
    /// <summary>Require an explicit key press or confirm click. Enter dismisses, even after navigation.</summary>
    public ConsoleKey? ExplicitConfirmKey { get; init; }
    public ConsoleKey? RejectKey { get; init; }
    public string CancelLabel { get; set; } = "Cancel";
    public override int Width => 52;
    public override int Height => 10;
    public override bool CapturesInput => IsOpen;
    public event Action<bool>? Closed;

    public void Open(bool confirmInitially = false) => (IsOpen, accept, Result) = (true, confirmInitially, null);
    public void Close(bool confirmed = false)
    {
        if (!IsOpen) return;
        IsOpen = false;
        Result = confirmed;
        Closed?.Invoke(confirmed);
    }

    public override bool Handle(InputEvent input, ControlContext context)
    {
        switch (input)
        {
            case KeyInput { Kind: KeyEventKind.Release }: break;
            case KeyInput { Key: ConsoleKey.Escape }: Close(); break;
            case KeyInput key when key.Key == RejectKey: Close(); break;
            case KeyInput { Key: ConsoleKey.Enter } when ExplicitConfirmKey.HasValue: Close(); break;
            case KeyInput key when ExplicitConfirmKey.HasValue:
                if (key.Kind == KeyEventKind.Press && !key.Alt && !key.Control && key.Key == ExplicitConfirmKey &&
                    (key.Flags & (KeyFlags.Super | KeyFlags.Meta | KeyFlags.Hyper | KeyFlags.Control | KeyFlags.Alt)) == 0) Close(true);
                break;
            case KeyInput { Key: ConsoleKey.Tab or ConsoleKey.LeftArrow or ConsoleKey.RightArrow }: accept = !accept; break;
            case KeyInput { Key: ConsoleKey.Enter or ConsoleKey.Spacebar }: Close(accept); break;
            case MouseInput { Kind: MouseKind.Press, Button: 0 } when context.Hit: Close(context.Index == 0); break;
        }
        return true;
    }

    public override void Draw(Frame f, Rect area)
    {
        if (!IsOpen || !Enabled) return;
        f.Input.Register(Id, area, this);
        f.Semantics?.Describe(Id, Role.Dialog, title, description: Message);
        f.Popup(this, area.Center(Width, Height));
    }

    void IPopup.Paint(Frame f, Rect anchor)
    {
        f.Canvas.Dim(f.Bounds, 0.65);
        var body = f.Panel(anchor, title, true);
        var lines = DisplayText.Wrap(Message, body.Width);
        for (var i = 0; i < Math.Min(lines.Count, body.Height - 2); i++) f.Text(body.Row(i), lines[i]);
        var (ok, cancel) = body.Row(body.Height - 1).SplitLeft(body.Width / 2, 1);
        DrawOption(ok, ConfirmLabel, 0, accept);
        DrawOption(cancel, CancelLabel, 1, !accept);
        void DrawOption(Rect row, string label, int index, bool selected)
        {
            var (ink, paper) = Colors(f, new(true, false, false), selected);
            f.Canvas.Fill(row, paper);
            f.Text(row, label, ink, CellStyle.Bold);
            f.Canvas.Register(row, Id, index);
            f.Semantics?.Add($"{Id}/button/{index}", Role.Button, label, row, selected ? SemanticState.Selected : 0,
                SemanticAction.Click, Id, Id, index);
        }
    }
}

public sealed class CommandPalette : Control, IPopup
{
    private readonly TextField query = new(256);
    private readonly Command[] commands;
    private readonly List<Command> matches = [];
    private int index;
    private (int X, int Y)? at;
    public bool IsOpen { get; private set; }
    public override bool CapturesInput => IsOpen;
    public override bool Editing => true;
    public override int Width => 58;
    public override int Height => 14;

    public CommandPalette(string id, params Command[] commands) : base(id) => this.commands = commands.ToArray();
    public void Open()
    {
        at = null;
        IsOpen = true;
        query.Set("");
        Filter();
    }
    public void OpenAt(int x, int y) { Open(); at = (x, y); }
    public void Close() => IsOpen = false;
    private void Filter()
    {
        index = 0;
        matches.Clear();
        foreach (var command in commands)
            if (command.Label.Contains(query.Text, StringComparison.OrdinalIgnoreCase)) matches.Add(command);
        if (query.Text.Length == 0) return;
        foreach (var command in commands)
        {
            if (command.Label.Contains(query.Text, StringComparison.OrdinalIgnoreCase)) continue;
            var i = 0;
            foreach (var c in command.Label)
                if (char.ToUpperInvariant(c) == char.ToUpperInvariant(query.Text[i]) && ++i == query.Text.Length)
                { matches.Add(command); break; }
        }
    }

    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (input is KeyInput { Key: ConsoleKey.Escape } || Click(input) && !context.Hit) Close();
        else if (input is KeyInput { Key: ConsoleKey.Enter } || Click(input))
        {
            var item = Click(input) ? context.Index : index;
            if ((uint)item < matches.Count && matches[item].CanExecute)
            {
                Close();
                matches[item].TryExecute();
            }
        }
        else if (input is KeyInput { Key: ConsoleKey.UpArrow or ConsoleKey.DownArrow or ConsoleKey.PageDown or ConsoleKey.PageUp } or MouseInput)
            ListNavigation.Move(input, matches.Count, Math.Max(1, context.Area.Height - 6), ref index);
        else if (((IControlInput)query).Handle(input, context)) Filter();
        return true;
    }

    public override void Draw(Frame f, Rect area)
    {
        if (!IsOpen || !Enabled) return;
        if (at is { } point)
        {
            var bounds = area;
            area = bounds.Center(Width, Math.Min(Height, commands.Length + 5));
            area = area with { X = Math.Clamp(point.X, bounds.X, bounds.Right - area.Width), Y = Math.Clamp(point.Y, bounds.Y, bounds.Bottom - area.Height) };
        }
        else area = area.Center(Width, Height);
        foreach (var command in commands) command.Bind(f);
        f.Input.Register(Id, area, this);
        f.Semantics?.Describe(Id, Role.Dialog, "Commands");
        f.Popup(this, area);
    }

    void IPopup.Paint(Frame f, Rect anchor)
    {
        f.Canvas.Dim(f.Bounds, 0.5);
        var body = f.Panel(anchor, "Commands", true);
        var t = Palette ?? f.Theme;
        f.Text(body.Row(0), query.Text.Length == 0 ? "Type to filter..." : query.Text[query.FirstVisible(body.Width)..], t.Primary);
        var rows = Math.Max(0, body.Height - 2);
        var first = Math.Max(0, index + 1 - rows);
        if (matches.Count == 0) f.Text(body.Row(2), "No matches", t.Muted);
        for (var i = 0; i < rows && first + i < matches.Count; i++)
        {
            var row = body.Row(i + 2);
            var (ink, paper) = Colors(f, new(true, false, false), first + i == index);
            f.Canvas.Fill(row, paper);
            var command = matches[first + i];
            f.Semantics?.Add($"{Id}/match/{first + i}", Role.MenuItem, command.Label, row,
                (command.CanExecute ? 0 : SemanticState.Disabled) | (first + i == index ? SemanticState.Selected : 0),
                SemanticAction.Click, Id, Id, first + i);
            f.Text(row, command.Label, command.CanExecute ? ink : t.Muted);
            if (command.Gesture is { } gesture && row.Width > DisplayText.Width(command.Label) + gesture.Length)
                f.Text(row.SplitLeft(row.Width - gesture.Length).Right, gesture, ink);
            f.Canvas.Register(row, Id, first + i);
        }
    }
}
