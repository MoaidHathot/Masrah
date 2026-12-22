namespace Masrah;

internal static class ListNavigation
{
    public static bool Move(InputEvent input, int count, int page, ref int index, bool horizontal = false)
    {
        if (count == 0) return false;
        long delta = input switch
        {
            MouseInput { IsWheel: true } m => (int)Math.Clamp(Math.Round(-3 * m.WheelDelta), -count, count),
            KeyInput key => key.Key switch
            {
                ConsoleKey.LeftArrow when horizontal => -1,
                ConsoleKey.RightArrow when horizontal => 1,
                ConsoleKey.UpArrow => -1,
                ConsoleKey.DownArrow => 1,
                ConsoleKey.Home => -count,
                ConsoleKey.End => count,
                ConsoleKey.PageUp => -Math.Max(1, page),
                ConsoleKey.PageDown => Math.Max(1, page),
                _ => 0
            },
            _ => 0
        };
        if (delta == 0) return false;
        index = (int)Math.Clamp(index + delta, 0, count - 1);
        return true;
    }
}

/// <summary>One terminal row per item. Only visible rows call the renderer.</summary>
public abstract class ListControl : Control
{
    private int count, selected, offset;
    private bool scrolling;
    private WheelAccumulator wheel;
    public override bool CapturesPointer => true;
    public override int Height { get; }
    public override bool CanFocus => Enabled && Count != 0;
    public int Count => count;
    public int Offset => offset;
    public int SelectedIndex
    {
        get => count == 0 ? -1 : selected;
        set => selected = Math.Clamp(value, 0, Math.Max(0, count - 1));
    }
    public event Action<int>? Invoked;

    protected ListControl(string id, int height) : base(id)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        Height = height;
    }

    protected void SetCount(int itemCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(itemCount);
        count = itemCount;
        SelectedIndex = selected;
    }

    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (Count == 0) return false;
        if (input is MouseInput mouse)
        {
            if (mouse.WheelDelta != 0) { SelectedIndex = selected + wheel.Consume(-mouse.WheelDelta); return true; }
            if (Click(input)) scrolling = Count > context.Area.Height && context.Area.Width > 1 && mouse.X == context.Area.Right - 1;
            if (scrolling && mouse.Button == 0)
            {
                var position = Math.Clamp((mouse.Y - context.Area.Y) / (double)Math.Max(1, context.Area.Height - 1), 0, 1);
                SelectedIndex = (int)Math.Round((Count - 1) * position);
                offset = (int)Math.Round(Math.Max(0, Count - context.Area.Height) * position);
                scrolling = mouse.Kind != MouseKind.Release;
                return true;
            }
        }
        if (Click(input))
        {
            if ((uint)context.Index >= Count) return true;
            SelectedIndex = context.Index;
            Invoke(selected);
            return true;
        }
        if (Activate(input)) { Invoke(selected); return true; }
        return ListNavigation.Move(input, Count, context.Area.Height, ref selected);
    }

    protected virtual void Invoke(int index) => Invoked?.Invoke(index);

    public override void Draw(Frame f, Rect area)
    {
        var view = area.Intersect(f.Canvas.Clip);
        if (view.IsEmpty) return;
        if (f.Canvas.Images.Count != 0) f.Canvas.Occlude(view);
        var state = CanFocus ? f.Input.Register(Id, view, this) : default;
        if (!CanFocus) f.Semantics?.Register(Id, view, this, false);
        offset = Math.Clamp(offset, Math.Max(0, selected - view.Height + 1), selected);
        offset = Math.Min(offset, Math.Max(0, count - view.Height));
        var rows = Math.Min(count - offset, view.Height);
        var scroll = count > view.Height && view.Width > 1;
        var thumb = scroll ? (long)offset * (view.Height - 1) / (count - view.Height) : -1;
        for (var i = 0; i < rows; i++)
        {
            var index = offset + i;
            var row = view.Row(i);
            if (CanFocus) f.Canvas.Register(row, Id, index);
            if (scroll)
            {
                var t = Palette ?? f.Theme;
                f.Canvas.Set(row.Right - 1, row.Y, i == thumb ? '#' : '|', i == thumb ? t.Primary : t.Muted);
                row = row with { Width = row.Width - 1 };
            }
            var hover = state.Hovered && row.Contains(f.Input.MouseX, f.Input.MouseY);
            var (ink, paper) = Colors(f, state with { Hovered = hover, Focused = state.Focused && index == selected }, index == selected);
            f.Canvas.Fill(row, paper);
            f.Canvas.PushClip(row);
            try
            {
                DrawRow(f, row, index, ink);
                if (f.Semantics is { } tree && this is not Table) DescribeRow(tree, f.Canvas, row, index);
            }
            finally { f.Canvas.PopClip(); }
        }
    }

    protected abstract void DrawRow(Frame f, Rect row, int index, Rgb ink);

    protected virtual void DescribeRow(SemanticTree tree, Canvas canvas, Rect row, int index)
    {
        var role = this switch { TreeView => Role.TreeItem, Menu => Role.MenuItem, _ => Role.ListItem };
        var label = this switch
        {
            SelectionList choices => choices.Options[index],
            TreeView branches => branches.NodeAt(index).Label,
            _ => ReadRow(canvas, row)
        };
        var actions = SemanticAction.Click | SemanticAction.Select;
        var flags = index == SelectedIndex ? SemanticState.Selected : SemanticState.None;
        if (this is SelectionList { Multiple: true } list)
        {
            actions |= SemanticAction.Toggle;
            flags = list.Marked.Contains(index) ? SemanticState.Selected | SemanticState.Checked : SemanticState.None;
        }
        if (this is Menu menu && !menu.EnabledAt(index)) flags |= SemanticState.Disabled;
        if (this is Menu) actions = SemanticAction.Click;
        if (this is TreeView view && view.NodeAt(index).Children.Count != 0)
        {
            actions |= SemanticAction.Expand;
            if (view.IsExpanded(index)) flags |= SemanticState.Expanded;
        }
        var parent = this is TreeView branchesView && branchesView.ParentAt(index) is var ancestor && ancestor >= Offset
            ? $"{Id}/item/{ancestor}" : Id;
        tree.Add($"{Id}/item/{index}", role, label, row, flags, actions, parent, Id, index);
    }

    private static string ReadRow(Canvas canvas, Rect row)
    {
        var text = new System.Text.StringBuilder();
        foreach (ref readonly var cell in canvas.Row(row.Y).Slice(row.X, row.Width))
        {
            if (cell.IsContinuation) continue;
            if (cell.Cluster == null) text.Append(cell.Glyph); else text.Append(cell.Cluster);
        }
        return text.ToString().Trim();
    }
}

public sealed class VirtualList : ListControl
{
    private readonly Action<Frame, Rect, int, bool> render;
    public VirtualList(string id, int count, Action<Frame, Rect, int, bool> drawRow, int height = 8)
        : base(id, height)
    {
        render = drawRow ?? throw new ArgumentNullException(nameof(drawRow));
        SetCount(count);
    }
    public void Resize(int count) => SetCount(count);
    protected override void DrawRow(Frame f, Rect row, int index, Rgb ink) => render(f, row, index, index == SelectedIndex);
}

public class SelectionList : ListControl
{
    private readonly HashSet<int> marked = [];
    public IReadOnlyList<string> Options { get; }
    public bool Multiple { get; }
    public string? Selected => SelectedIndex >= 0 ? Options[SelectedIndex] : null;
    public IReadOnlySet<int> Marked => marked;

    public SelectionList(string id, IEnumerable<string> options, bool multiple = false, int height = 8) : base(id, height)
    {
        Options = options.ToArray();
        Multiple = multiple;
        SetCount(Options.Count);
    }

    protected override void Invoke(int index)
    {
        if (Multiple && !marked.Remove(index)) marked.Add(index);
        base.Invoke(index);
    }

    protected override void DrawRow(Frame f, Rect row, int index, Rgb ink)
    {
        if (Multiple)
        {
            f.Text(row, marked.Contains(index) ? "[x]" : "[ ]", ink);
            row = row.SplitLeft(4).Right;
        }
        f.Text(row, Options[index], ink);
    }
}

public sealed class Menu : SelectionList
{
    private readonly Command[] snapshot;
    internal bool EnabledAt(int index) => snapshot[index].CanExecute;
    public Menu(string id, params Command[] commands) : base(id, commands.Select(c => c.Label), height: Math.Max(1, commands.Length))
    {
        snapshot = commands.ToArray();
        Invoked += index => snapshot[index].TryExecute();
    }
    protected override void DrawRow(Frame f, Rect row, int index, Rgb ink)
    {
        var command = snapshot[index];
        command.Bind(f);
        base.DrawRow(f, row, index, command.CanExecute ? ink : f.Theme.Muted);
    }
}
