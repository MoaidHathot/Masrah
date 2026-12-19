namespace Masrah.Workspaces;

/// <summary>Write receives the underlying data item. For value types supply an explicit backing-store update.</summary>
public sealed record GridColumn<T>(string Header, Track Width, Func<T, string> Read,
    Action<T, string>? Write = null, Comparison<T>? Compare = null);

/// <summary>Direct indexing until a filter or sort is requested. Only intersecting cells are formatted for paint.</summary>
public sealed class DataGrid<T> : Control
{
    private IReadOnlyList<T> data;
    private readonly GridColumn<T>[] columns;
    private readonly Rect[] slots;
    private readonly Track[] tracks;
    private readonly TextField editor = new();
    private int[]? order;
    private int row, col, top, sorted = -1, resize = -1;
    private bool descending, editing;
    private Predicate<T>? filter;

    public DataGrid(string id, IReadOnlyList<T> source, params GridColumn<T>[] columns) : base(id)
    {
        if (columns.Length == 0) throw new ArgumentException("Supply a column.", nameof(columns));
        this.columns = columns.ToArray();
        tracks = columns.Select(c => c.Width).ToArray();
        slots = new Rect[columns.Length];
        data = source;
    }

    public override int Height => 12;
    public override bool CapturesPointer => true;
    public override bool Editing => editing;
    public override bool CapturesInput => editing;
    public Func<T, object?>? Key { get; init; }
    public int Count => order?.Length ?? data.Count;
    public int Row { get => Count > 0 ? row : -1; set => row = Math.Clamp(value, 0, Math.Max(0, Count - 1)); }
    public int Column { get => col; set => col = Math.Clamp(value, 0, columns.Length - 1); }
    public int SourceIndex => Row < 0 ? -1 : order?[row] ?? row;
    public T? Selected => SourceIndex < 0 ? default : data[SourceIndex];
    public string? Error { get; private set; }
    public event Action<T>? Invoked;
    public void SetItems(IReadOnlyList<T> items)
    {
        var before = SourceIndex;
        var id = before >= 0 && before < data.Count && Key != null ? Key(data[before]) : null;
        data = items;
        if (Key != null && before >= 0)
        {
            before = -1;
            for (var i = 0; i < items.Count; i++)
                if (Equals(Key(items[i]), id)) { before = i; break; }
        }
        Refresh(before);
    }
    public void Filter(Predicate<T>? predicate) { filter = predicate; Refresh(SourceIndex); }
    public void Sort(int column, bool reverse = false)
    {
        if (column < -1 || column >= columns.Length) throw new ArgumentOutOfRangeException(nameof(column));
        (sorted, descending) = (column, reverse);
        Refresh(SourceIndex);
    }
    public void ResizeColumn(int index, int width) => tracks[index] = Track.Fixed(Math.Max(2, width));
    private void Refresh(int previous)
    {
        editing = false;
        Error = null;
        if (filter == null && sorted < 0) { order = null; Row = previous; return; }
        var list = Enumerable.Range(0, data.Count);
        if (filter is { } predicate) list = list.Where(i => predicate(data[i]));
        order = list.ToArray();
        if (sorted >= 0)
        {
            var column = columns[sorted];
            // Decorate once: never call the formatter O(n log n) times during sorting.
            var values = column.Compare == null ? new string?[data.Count] : null;
            if (values != null) foreach (var i in order) values[i] = column.Read(data[i]);
            Array.Sort(order, (i, j) =>
            {
                var a = descending ? j : i;
                var b = descending ? i : j;
                var result = column.Compare?.Invoke(data[a], data[b]) ?? StringComparer.OrdinalIgnoreCase.Compare(values![a], values[b]);
                return result != 0 ? result : i.CompareTo(j);
            });
        }
        Row = Array.IndexOf(order, previous);
    }
    private bool BeginEdit()
    {
        if (Count == 0 || columns[col].Write == null) return false;
        editing = true;
        editor.Set(columns[col].Read(Selected!));
        editor.SelectAll();
        return true;
    }
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (editing)
        {
            if (input is KeyInput { Key: ConsoleKey.Escape }) { editing = false; Error = null; }
            else if (input is KeyInput { Key: ConsoleKey.Enter })
            {
                try { columns[col].Write!(Selected!, editor.Text); Refresh(SourceIndex); }
                catch (Exception e) when (e is FormatException or OverflowException or ArgumentException) { Error = e.Message; }
            }
            else if (input is KeyInput or PasteInput) ((IControlInput)editor).Handle(input, context);
            return true;
        }
        if (input is MouseInput m)
        {
            if (m.Kind is MouseKind.WheelUp or MouseKind.WheelDown) { Row += m.Kind == MouseKind.WheelUp ? -3 : 3; return true; }
            if (resize >= 0 && m.Kind is MouseKind.Move or MouseKind.Release)
            {
                ResizeColumn(resize, Math.Min(m.X, context.Area.Right) - slots[resize].X);
                if (m.Kind == MouseKind.Release) resize = -1;
                return true;
            }
            if (!Click(input) || !context.Hit) return false;
            resize = -1;
            for (var i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                if (slot.IsEmpty || m.X < slot.X || m.X > slot.Right) continue;
                col = i;
                if (m.Y == context.Area.Y)
                {
                    if (m.X == slot.Right) resize = i;
                    else Sort(i, sorted == i && !descending);
                }
                else if (top + m.Y - context.Area.Y - 1 < Count)
                {
                    var index = top + m.Y - context.Area.Y - 1;
                    if (Row == index && m.Modifiers.HasFlag(ConsoleModifiers.Shift)) BeginEdit();
                    Row = index;
                }
                return true;
            }
        }
        if (input is not KeyInput k) return false;
        switch (k.Key)
        {
            case ConsoleKey.LeftArrow when k.Shift: ResizeColumn(col, slots[col].Width - 1); break;
            case ConsoleKey.RightArrow when k.Shift: ResizeColumn(col, slots[col].Width + 1); break;
            case ConsoleKey.LeftArrow: Column--; break;
            case ConsoleKey.RightArrow: Column++; break;
            case ConsoleKey.UpArrow: Row--; break;
            case ConsoleKey.DownArrow: Row++; break;
            case ConsoleKey.PageDown: Row += Math.Max(1, context.Area.Height - 1); break;
            case ConsoleKey.PageUp: Row -= Math.Max(1, context.Area.Height - 1); break;
            case ConsoleKey.Home: Row = 0; break;
            case ConsoleKey.End: Row = Count - 1; break;
            case ConsoleKey.Spacebar: Sort(col, sorted == col && !descending); break;
            case ConsoleKey.Enter or ConsoleKey.F2:
                if (!BeginEdit() && Count > 0) Invoked?.Invoke(Selected!);
                break;
            default: return false;
        }
        return true;
    }
    public override void Draw(Frame f, Rect area)
    {
        var state = Register(f, area);
        f.Semantics?.Describe(Id, Role.Table, Id);
        var t = Palette ?? f.Theme;
        area.Row(0).Split(tracks, slots, true, 1);
        var lines = Math.Max(0, area.Height - 1);
        Row = row;
        top = Math.Min(Math.Max(0, Count - lines), Math.Clamp(top, Math.Max(0, row + 1 - Math.Max(1, lines)), row));
        for (var j = 0; j < slots.Length; j++)
        {
            var slot = slots[j];
            if (slot.IsEmpty) continue;
            f.Text(slot, columns[j].Header, j == col && state.Focused ? t.Accent : t.Primary, CellStyle.Bold);
            if (sorted == j) f.Canvas.Set(slot.Right - 1, slot.Y, descending ? 'v' : '^', t.Accent);
            if (slot.Right < area.Right) f.Canvas.Set(slot.Right, slot.Y, '|', t.Muted);
        }
        for (var i = 0; i < lines && top + i < Count; i++)
        {
            var index = top + i;
            var item = data[order?[index] ?? index];
            var rowId = f.Semantics == null ? null : $"{Id}/row/{order?[index] ?? index}";
            var bounds = area.Row(i + 1);
            if (f.Semantics != null) f.Semantics.Add(rowId!, Role.Row, "", bounds,
                index == Row ? SemanticState.Selected : 0, SemanticAction.Select | SemanticAction.Click, Id, Id);
            for (var j = 0; j < slots.Length; j++)
            {
                var cell = slots[j] with { Y = area.Y + i + 1 };
                if (cell.IsEmpty) continue;
                var selected = index == Row && j == col;
                if (index == Row) f.Canvas.Fill(cell, selected && state.Focused ? t.Primary : t.Surface);
                var text = selected && editing ? editor.Text[editor.FirstVisible(cell.Width)..] : columns[j].Read(item);
                f.Text(cell, text, selected && state.Focused ? t.Background : t.Text);
                if (f.Semantics is { } tree)
                {
                    if (j == 0) tree.Describe(rowId!, Role.Row, text);
                    tree.Add($"{rowId}/{j}", Role.Cell, text, cell, selected ? SemanticState.Selected : 0,
                        SemanticAction.Click | SemanticAction.Select, rowId, Id, description: columns[j].Header);
                }
                if (selected && editing)
                    f.Canvas.SetBackground(cell.X + Math.Min(cell.Width - 1, DisplayText.Width(editor.Text[editor.FirstVisible(cell.Width)..editor.Cursor])), cell.Y, t.Accent);
            }
        }
        if (Error != null) f.Text(area.Row(area.Height - 1), Error, t.Danger);
    }
}
