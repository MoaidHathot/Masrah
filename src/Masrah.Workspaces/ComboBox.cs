namespace Masrah.Workspaces;

/// <summary>Editable query and inline suggestion list; Enter commits, Esc restores the old value.</summary>
public sealed class ComboBox : FormField<string, ComboBox>, IDisposable
{
    private readonly TextField query = new(512);
    private readonly string[]? choices;
    private readonly Operation<string, string[]>? operation;
    private string[] matches = [];
    private int selected, top;
    private bool open;
    private Action? wake;
    private CancellationToken scene;
    public ComboBox(string id, IEnumerable<string> options) : base(id, "") => choices = options.ToArray();
    public ComboBox(string id, Func<string, CancellationToken, Task<string[]>> search, int debounceMs = 200) : base(id, "")
    {
        operation = new((q, _, token) => search(q, token));
        operation.Debounce(TimeSpan.FromMilliseconds(debounceMs));
    }
    public override bool Editing => open;
    public override bool CapturesInput => open;
    public override int Height => 6;
    public bool Loading => operation?.IsRunning == true;
    private void Refresh()
    {
        selected = top = 0;
        if (operation != null) { matches = []; _ = operation.Start(query.Text, scene, wake); }
        else matches = choices!.Where(s => s.Contains(query.Text, StringComparison.OrdinalIgnoreCase)).ToArray();
    }
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (!open)
        {
            if (!Activate(input) && input is not (KeyInput { IsText: true } or KeyInput { Key: ConsoleKey.DownArrow } or PasteInput)) return false;
            open = true;
            query.Set("");
            if (Activate(input) || input is KeyInput { Key: ConsoleKey.DownArrow }) { Refresh(); return true; }
        }
        if (input is KeyInput { Key: ConsoleKey.Escape } || Click(input) && !context.Hit) { open = false; operation?.Cancel(); }
        else if (input is KeyInput { Key: ConsoleKey.Enter or ConsoleKey.Tab } || Click(input) && input is MouseInput m && m.Y > context.Area.Y)
        {
            if (input is MouseInput click) selected = top + click.Y - context.Area.Y - 1;
            if ((uint)selected < matches.Length) { Value = matches[selected]; open = false; }
        }
        else if (input is KeyInput { Key: ConsoleKey.DownArrow or ConsoleKey.UpArrow } or MouseInput { Kind: MouseKind.WheelDown or MouseKind.WheelUp })
            selected = Math.Clamp(selected + (input is KeyInput { Key: ConsoleKey.DownArrow } or MouseInput { Kind: MouseKind.WheelDown } ? 1 : -1), 0, Math.Max(0, matches.Length - 1));
        else if (input is KeyInput or PasteInput && ((IControlInput)query).Handle(input, context)) Refresh();
        return true;
    }
    protected override void DrawField(Frame frame, Rect area)
    {
        if (operation != null) (scene, wake) = (frame.SceneToken, frame.Wake);
        var state = Register(frame, open ? area : area.Row(0));
        frame.Semantics?.Describe(Id, Role.ComboBox, Caption,
            (open ? SemanticState.Expanded : 0) | (Loading ? SemanticState.Busy : 0),
            SemanticAction.Click | SemanticAction.Edit | SemanticAction.Expand);
        if (!open) { frame.Text(area, $"{Caption}: {Value} v", Colors(frame, state).Ink); return; }
        if (operation?.State.Result is { } result) matches = result;
        EditLine.Draw(frame, area.Row(0), query);
        if (matches.Length == 0) frame.Text(area.Row(1), Loading ? "Loading..." : operation?.Error?.Message ?? "No matches", frame.Theme.Muted);
        selected = Math.Clamp(selected, 0, Math.Max(0, matches.Length - 1));
        top = Math.Max(0, selected - Math.Max(0, area.Height - 2));
        for (var i = top; i < matches.Length && i - top < area.Height - 1; i++)
        {
            var line = area.Row(1 + i - top);
            var (ink, paper) = Colors(frame, state, i == selected);
            frame.Canvas.Fill(line, paper);
            frame.Text(line, matches[i], ink);
            frame.Semantics?.Add($"{Id}/option/{i}", Role.Option, matches[i], line,
                matches[i] == Value ? SemanticState.Selected : 0, SemanticAction.Select | SemanticAction.Click, Id, Id);
        }
    }
    public void Dispose() => operation?.Dispose();
}
