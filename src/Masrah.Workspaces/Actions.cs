namespace Masrah.Workspaces;

public sealed class Toolbar(string id, CommandMap commands) : IWidget
{
    public int Width => 80;
    public int Height => 1;
    public void Draw(Frame frame, Rect area) => frame.ShortcutBar(area, commands, id);
}

/// <summary>Draw after the view. Opens at right-click or with Shift+F10.</summary>
public sealed class ContextMenu(string id, params Command[] commands) : IWidget
{
    private readonly CommandPalette palette = new(id, commands);
    public int Width => palette.Width;
    public int Height => palette.Height;
    public bool IsOpen => palette.IsOpen;
    public void Draw(Frame frame, Rect area)
    {
        foreach (var e in frame.Input.Events)
        {
            if (e is MouseInput { Button: 2, Kind: MouseKind.Press } m && area.Contains(m.X, m.Y)) palette.OpenAt(m.X, m.Y);
            if (e is KeyInput { Key: ConsoleKey.F10, Shift: true }) palette.Open();
        }
        frame.Widget(palette, area);
    }
}

public sealed class Breadcrumbs(string id, params string[] path) : Control(id)
{
    public int Index { get; private set; } = Math.Max(0, path.Length - 1);
    public void Select(int index) => Index = Math.Clamp(index, 0, Math.Max(0, path.Length - 1));
    public event Action<int>? Chosen;
    public override bool CanFocus => Enabled && path.Length > 0;
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (Click(input)) Index = context.Index;
        if (Activate(input)) Chosen?.Invoke(Index);
        else if (input is KeyInput { Key: ConsoleKey.LeftArrow or ConsoleKey.RightArrow } k)
            Index = Math.Clamp(Index + (k.Key == ConsoleKey.LeftArrow ? -1 : 1), 0, path.Length - 1);
        else return false;
        return true;
    }
    public override void Draw(Frame f, Rect area)
    {
        if (!CanFocus) return;
        var state = f.Input.Register(Id, area, this);
        var x = area.X;
        for (var i = 0; i < path.Length && x < area.Right; i++)
        {
            if (i > 0) x += f.Canvas.Text(x, area.Y, " / ", f.Theme.Muted, maxWidth: area.Right - x);
            var w = f.Canvas.Text(x, area.Y, path[i], i == Index ? Colors(f, state).Ink : f.Theme.Muted, maxWidth: area.Right - x);
            f.Canvas.Register(new(x, area.Y, w, 1), Id, i);
            x += w;
        }
    }
}

public class Paginator : Control
{
    private int page;
    public int Count { get; }
    public int Page => page;
    public event Action<int>? Changed;
    public Func<int, int, bool>? CanMove { get; set; }
    public Paginator(string id, int count) : base(id)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        Count = count;
    }
    public bool Go(int target)
    {
        if ((uint)target >= Count || target == page || CanMove?.Invoke(page, target) == false) return false;
        page = target;
        Changed?.Invoke(page);
        return true;
    }
    public override bool Handle(InputEvent input, ControlContext context)
    {
        var next = input switch
        {
            MouseInput { Kind: MouseKind.Press, Button: 0 } m => Page + (m.X < context.Area.X + context.Area.Width / 2 ? -1 : 1),
            KeyInput { Key: ConsoleKey.LeftArrow or ConsoleKey.PageUp } => Page - 1,
            KeyInput { Key: ConsoleKey.RightArrow or ConsoleKey.PageDown or ConsoleKey.Enter } => Page + 1,
            KeyInput { Key: ConsoleKey.Home } => 0,
            KeyInput { Key: ConsoleKey.End } => Count - 1,
            _ => -1
        };
        return next >= 0 && Go(next);
    }
    public override void Draw(Frame frame, Rect area)
    {
        var bar = area.Row(0);
        var state = Register(frame, bar);
        var text = $"<  {Page + 1} / {Count}  >";
        frame.Text(bar.Center(text.Length, 1), text, Colors(frame, state).Ink);
    }
}

public sealed class Stepper(string id, params IWidget[] steps) : Paginator(id, steps.Length)
{
    public override int Height => 1 + steps.Max(s => s.Height);
    public override void Draw(Frame frame, Rect area)
    {
        frame.Widget(steps[Page], area.Row(0, area.Height - 1));
        base.Draw(frame, area.Row(area.Height - 1));
    }
}

public sealed class ReorderList<T>(string id, IList<T> items, Func<T, string> label, int height = 8) : ListControl(id, height)
{
    private int source = -1;
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (Click(input) && input is MouseInput m) source = Count > context.Area.Height && m.X == context.Area.Right - 1 ? -1 : context.Index;
        if (input is MouseInput { Kind: MouseKind.Release } && source >= 0)
        {
            if (context.Hit) Move(source, context.Index);
            source = -1;
            return true;
        }
        if (input is KeyInput { Shift: true, Key: ConsoleKey.UpArrow or ConsoleKey.DownArrow } k)
        { Move(SelectedIndex, SelectedIndex + (k.Key == ConsoleKey.UpArrow ? -1 : 1)); return true; }
        return base.Handle(input, context);
    }
    private void Move(int from, int to)
    {
        if ((uint)from >= items.Count || (uint)to >= items.Count || from == to) return;
        Reordering?.Invoke(from, to);
        var item = items[from];
        items.RemoveAt(from);
        items.Insert(to, item);
        SelectedIndex = to;
    }
    public event Action<int, int>? Reordering;
    public void Refresh() => SetCount(items.Count);
    public override void Draw(Frame f, Rect area) { Refresh(); base.Draw(f, area); }
    protected override void DrawRow(Frame f, Rect row, int index, Rgb ink) => f.Text(row, label(items[index]), ink);
}
