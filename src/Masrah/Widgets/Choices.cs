namespace Masrah;

public abstract class SwitchControl<TSelf>(string id) : FormField<bool, TSelf>(id, false)
    where TSelf : SwitchControl<TSelf>
{
    protected abstract string Mark { get; }
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (!Activate(input)) return false;
        Value = !Value;
        return true;
    }

    protected override void DrawField(Frame f, Rect area)
    {
        var state = Register(f, area);
        var (ink, paper) = Colors(f, state);
        var theme = Palette ?? f.Theme;
        var row = area.Row(0);
        f.Canvas.Fill(row, paper);
        f.Text(row, Mark, Error is not null ? theme.Danger : Value && Enabled ? theme.Success : ink, CellStyle.Bold);
        f.Text(row.SplitLeft(Mark.Length + 1).Right, Caption, ink, state.Focused ? CellStyle.Bold : CellStyle.None);
    }
}

public sealed class Checkbox(string id) : SwitchControl<Checkbox>(id)
{
    public static Checkbox Create(string id) => new(id);
    protected override string Mark => Value ? "[x]" : "[ ]";
}

public sealed class Toggle(string id) : SwitchControl<Toggle>(id)
{
    public static Toggle Create(string id) => new(id);
    protected override string Mark => Value ? "[  ON]" : "[OFF ]";
}

public abstract class ChoiceControl<TSelf>(string id) : FormField<string, TSelf>(id, "")
    where TSelf : ChoiceControl<TSelf>
{
    private string[] items = [];
    private readonly Dictionary<string, int> indices = new(StringComparer.Ordinal);
    public override bool CanFocus => Enabled && items.Length > 0;
    public IReadOnlyList<string> Items => items;
    public int SelectedIndex
    {
        get => indices.GetValueOrDefault(Value, -1);
        set => Value = items[value];
    }

    public TSelf Options(params string[] choices) => Options((IEnumerable<string>)choices);
    public TSelf Options(IEnumerable<string> choices)
    {
        var next = choices.ToArray();
        if (next.Any(string.IsNullOrWhiteSpace) || next.Distinct(StringComparer.Ordinal).Count() != next.Length)
            throw new ArgumentException("Choices must be unique and nonempty.", nameof(choices));
        items = next;
        indices.Clear();
        for (var i = 0; i < items.Length; i++) indices.Add(items[i], i);
        if (SelectedIndex < 0) Value = items.Length == 0 ? "" : items[0];
        return (TSelf)this;
    }

    protected override string Normalize(string next) => items.Length == 0 || indices.ContainsKey(next)
        ? next : throw new ArgumentException("Value must be one of the available choices.", nameof(next));

    protected bool Navigate(InputEvent input, int rows = 1)
    {
        var index = SelectedIndex;
        if (!ListNavigation.Move(input, items.Length, rows, ref index, horizontal: true)) return false;
        SelectedIndex = index;
        return true;
    }
}

public abstract class ChoiceStrip<TSelf>(string id) : ChoiceControl<TSelf>(id) where TSelf : ChoiceStrip<TSelf>
{
    protected abstract bool Radio { get; }
    public override int Height => Radio ? 2 : 1;
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (Radio && input is MouseInput { Kind: MouseKind.Press } m && m.Y == context.Area.Y) return true;
        if (Click(input) && (uint)context.Index < Items.Count) SelectedIndex = context.Index;
        else if (input is KeyInput { Key: ConsoleKey.Spacebar or ConsoleKey.Enter }) SelectedIndex = (SelectedIndex + 1) % Items.Count;
        else return Navigate(input);
        return true;
    }

    protected override void DrawField(Frame f, Rect area)
    {
        // A partially clipped caption still needs a tab stop so the form can scroll it into view.
        var state = Register(f, area);
        var t = Palette ?? f.Theme;
        if (Radio) f.Text(area.Row(0), Caption, Error is null ? t.Muted : t.Danger);
        var row = area.Row(Height - 1);
        if (Items.Count == 0 || row.IsEmpty) return;
        var slots = Math.Min(Items.Count, Math.Max(1, row.Width / (Radio ? 8 : 5)));
        var first = Math.Clamp(SelectedIndex - slots / 2, 0, Items.Count - slots);
        for (var i = 0; i < slots; i++)
        {
            var index = first + i;
            var left = row.Width * i / slots;
            var cell = new Rect(row.X + left, row.Y, row.Width * (i + 1) / slots - left, 1);
            var selected = index == SelectedIndex;
            var (ink, paper) = Colors(f, state, selected);
            f.Semantics?.Add($"{Id}/option/{index}", Radio ? Role.Radio : Role.Tab, Items[index], cell,
                selected ? SemanticState.Selected | (Radio ? SemanticState.Checked : 0) : 0,
                SemanticAction.Select | SemanticAction.Click, Id, Id, index);
            f.Canvas.Fill(cell, paper);
            if (CanFocus) f.Canvas.Register(cell, Id, index);
            if (Radio && cell.Width > 4)
            {
                f.Text(cell, selected ? "(*)" : "( )", ink);
                cell = cell.SplitLeft(4).Right;
            }
            f.Text(cell, Items[index], ink, selected ? CellStyle.Bold : CellStyle.None);
        }
    }
}

public sealed class RadioGroup(string id) : ChoiceStrip<RadioGroup>(id)
{
    public static RadioGroup Create(string id) => new(id);
    protected override bool Radio => true;
}

public sealed class Tabs(string id) : ChoiceStrip<Tabs>(id)
{
    public static Tabs Create(string id) => new(id);
    protected override bool Radio => false;
}

public sealed class Select(string id) : ChoiceControl<Select>(id), IPopup
{
    private int highlight, rows;
    public static Select Create(string id) => new(id);
    public override int Height => 2;
    public bool IsOpen { get; private set; }
    public override bool CapturesInput => IsOpen;

    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (!IsOpen)
        {
            if (!Activate(input) && input is not KeyInput { Key: ConsoleKey.DownArrow, Alt: true }) return Navigate(input);
            IsOpen = true;
            highlight = SelectedIndex;
            return true;
        }
        if (Click(input))
        {
            if (context.Hit && (uint)context.Index < Items.Count) SelectedIndex = context.Index;
            IsOpen = false;
        }
        else if (input is KeyInput { Key: ConsoleKey.Escape or ConsoleKey.Tab }) IsOpen = false;
        else if (Activate(input))
        {
            if ((uint)highlight < Items.Count) SelectedIndex = highlight;
            IsOpen = false;
        }
        else ListNavigation.Move(input, Items.Count, rows, ref highlight);
        return true;
    }

    protected override void DrawField(Frame f, Rect area)
    {
        if (!CanFocus) IsOpen = false;
        var state = Register(f, area);
        var t = Palette ?? f.Theme;
        var (ink, paper) = Colors(f, state);
        f.Text(area.Row(0), Caption, Error is null ? t.Muted : t.Danger);
        var row = area.Row(1);
        f.Canvas.Fill(row, paper);
        f.Text(row.SplitLeft(row.Width - 2).Left, Value, ink, CellStyle.Bold);
        if (!row.IsEmpty) f.Canvas.Set(row.Right - 1, row.Y, IsOpen ? '^' : 'v', ink);
        if (IsOpen) f.Popup(this, area);
    }

    void IPopup.Paint(Frame f, Rect anchor)
    {
        if (!CanFocus) return;
        var room = Math.Max(anchor.Y, f.Bounds.Bottom - anchor.Bottom);
        rows = Math.Clamp(room, 1, Math.Min(8, Items.Count));
        var y = anchor.Bottom + rows <= f.Bounds.Bottom ? anchor.Bottom : Math.Max(0, anchor.Y - rows);
        var box = new Rect(anchor.X, y, anchor.Width, rows).Intersect(f.Bounds);
        highlight = Math.Clamp(highlight, 0, Items.Count - 1);
        var first = Math.Clamp(highlight - rows / 2, 0, Items.Count - rows);
        f.Canvas.Occlude(box);
        for (var i = 0; i < rows; i++)
        {
            var row = box.Row(i);
            var (ink, paper) = Colors(f, new(true, false, false), first + i == highlight);
            f.Canvas.Fill(row, paper);
            f.Text(row, Items[first + i], ink);
            f.Canvas.Register(row, Id, first + i);
            f.Semantics?.Add($"{Id}/option/{first + i}", Role.Option, Items[first + i], row,
                SelectedIndex == first + i ? SemanticState.Selected : 0, SemanticAction.Select | SemanticAction.Click, Id, Id, first + i);
        }
    }
}
