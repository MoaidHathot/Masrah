namespace Masrah;

public readonly record struct TableColumn(string Header, Track Width);

/// <summary>Fixed header and a virtualized body. Cell lookup only runs for visible columns and rows.</summary>
public sealed class Table : ListControl
{
    private readonly TableColumn[] columns;
    private readonly Track[] tracks;
    private readonly Rect[] slots;
    private readonly Func<int, int, string> cell;
    private (int Row, string? Text)[]? cache;

    public Table(string id, int count, IEnumerable<TableColumn> columns, Func<int, int, string> cell, int height = 10)
        : base(id, height)
    {
        this.columns = columns.ToArray();
        if (this.columns.Length == 0) throw new ArgumentException("Supply at least one column.", nameof(columns));
        tracks = this.columns.Select(c => c.Width).ToArray();
        slots = new Rect[tracks.Length];
        this.cell = cell;
        SetCount(count);
    }

    /// <summary>Opt in for static data. Only requested cells are cached, in a bounded ring of row slots.</summary>
    public Table CacheRows(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        cache = capacity == 0 ? null : new (int, string?)[checked(capacity * columns.Length)];
        return this;
    }
    public void InvalidateRows() { if (cache != null) Array.Clear(cache); }
    public void Resize(int count) { SetCount(count); InvalidateRows(); }
    private string Read(int row, int column)
    {
        if (cache == null) return cell(row, column);
        ref var entry = ref cache[(row % (cache.Length / columns.Length)) * columns.Length + column];
        if (entry.Row == row && entry.Text != null) return entry.Text;
        var text = cell(row, column);
        entry = (row, text);
        return text;
    }
    public override void Draw(Frame f, Rect area)
    {
        var header = area.Row(0);
        if (header.IsEmpty) return;
        if (Count > area.Height - 1 && header.Width > 1) header = header with { Width = header.Width - 1 };
        header.Split(tracks, slots, horizontal: true, gap: 1);
        for (var i = 0; i < slots.Length; i++)
            f.Text(slots[i], columns[i].Header, (Palette ?? f.Theme).Primary, CellStyle.Bold);
        base.Draw(f, area.Below(1));
    }

    protected override void DrawRow(Frame f, Rect row, int index, Rgb ink)
    {
        var owner = f.Semantics?.Add($"{Id}/row/{index}", Role.Row, "", row,
            index == SelectedIndex ? SemanticState.Selected : 0, SemanticAction.Select | SemanticAction.Click, Id, Id, index);
        for (var i = 0; i < slots.Length; i++)
        {
            var rect = slots[i] with { Y = row.Y };
            if (rect.Intersect(row).IsEmpty) continue;
            var text = Read(index, i);
            f.Text(rect, text, ink);
            if (owner == null) continue;
            if (owner.Label.Length == 0) owner.Label = text;
            f.Semantics!.Add($"{owner.Id}/{i}", Role.Cell, text, rect, actions: SemanticAction.Click,
                parentId: owner.Id, controlId: Id, index: index, description: columns[i].Header);
        }
    }
}

public sealed class TreeNode(string label, params TreeNode[] children)
{
    public string Label { get; } = label;
    public IReadOnlyList<TreeNode> Children { get; } = Array.AsReadOnly(children.ToArray());
}

public sealed class TreeView : ListControl
{
    private readonly TreeNode[] roots;
    private readonly HashSet<TreeNode> open = [];
    private readonly List<(TreeNode Node, int Depth, int Parent)> visible = [];
    public TreeNode? Selected => SelectedIndex < 0 ? null : visible[SelectedIndex].Node;
    internal TreeNode NodeAt(int index) => visible[index].Node;
    internal int ParentAt(int index) => visible[index].Parent;
    internal bool IsExpanded(int index) => open.Contains(NodeAt(index));

    public TreeView(string id, params TreeNode[] roots) : base(id, 10)
    {
        this.roots = roots.ToArray();
        Rebuild();
    }

    private void Rebuild()
    {
        visible.Clear();
        var stack = new Stack<(TreeNode Node, int Depth, int Parent)>();
        for (var i = roots.Length - 1; i >= 0; i--) stack.Push((roots[i], 0, -1));
        while (stack.TryPop(out var item))
        {
            visible.Add(item);
            if (!open.Contains(item.Node)) continue;
            for (var i = item.Node.Children.Count - 1; i >= 0; i--)
                stack.Push((item.Node.Children[i], item.Depth + 1, visible.Count - 1));
        }
        SetCount(visible.Count);
    }

    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (Selected is { } node)
        {
            if (input is KeyInput { Key: ConsoleKey.RightArrow })
            {
                if (node.Children.Count > 0)
                {
                    if (open.Add(node)) Rebuild();
                    else SelectedIndex++;
                }
                return true;
            }
            if (input is KeyInput { Key: ConsoleKey.LeftArrow })
            {
                if (open.Remove(node)) Rebuild();
                else if (visible[SelectedIndex].Parent >= 0) SelectedIndex = visible[SelectedIndex].Parent;
                return true;
            }
        }
        return base.Handle(input, context);
    }

    protected override void Invoke(int index)
    {
        var node = visible[index].Node;
        if (node.Children.Count > 0)
        {
            if (!open.Remove(node)) open.Add(node);
            Rebuild();
        }
        base.Invoke(index);
    }

    protected override void DrawRow(Frame f, Rect row, int index, Rgb ink)
    {
        var (node, depth, _) = visible[index];
        var body = row.SplitLeft(2 * depth).Right;
        if (node.Children.Count > 0) f.Text(body, open.Contains(node) ? "-" : "+", ink, CellStyle.Bold);
        f.Text(body.SplitLeft(2).Right, node.Label, ink);
    }
}

/// <summary>Read-only directory browser. Enumeration happens on navigation or explicit refresh, never during drawing.</summary>
public sealed class FileBrowser : ListControl
{
    private readonly record struct Entry(string Name, string Path, bool Directory);
    private List<Entry> entries = [];
    public string DirectoryPath { get; private set; } = "";
    public string? SelectedPath => SelectedIndex < 0 ? null : entries[SelectedIndex].Path;
    public string? Error { get; private set; }
    public event Action<string>? FileSelected;

    public FileBrowser(string id, string directory, int height = 12) : base(id, height) => Navigate(directory);

    public bool Navigate(string directory)
    {
        try
        {
            var dir = new DirectoryInfo(directory);
            var next = new List<Entry>();
            if (dir.Parent is { } parent) next.Add(new("..", parent.FullName, true));
            foreach (var item in dir.EnumerateFileSystemInfos().OrderByDescending(e => e is DirectoryInfo)
                         .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
                next.Add(new(DisplayText.Sanitize(item.Name), item.FullName, item is DirectoryInfo));
            DirectoryPath = dir.FullName;
            entries = next;
            SetCount(entries.Count);
            SelectedIndex = 0;
            Error = null;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Error = DisplayText.Sanitize(e.Message);
            return false;
        }
    }

    public override void Draw(Frame f, Rect area)
    {
        var t = Palette ?? f.Theme;
        f.Text(area.Row(0), Error ?? DirectoryPath, Error is null ? t.Primary : t.Danger);
        base.Draw(f, area.Below(1));
    }

    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (input is KeyInput { Key: ConsoleKey.Backspace } && entries.Count > 0 && entries[0].Name == "..")
        {
            Navigate(entries[0].Path);
            return true;
        }
        return base.Handle(input, context);
    }

    protected override void Invoke(int index)
    {
        var entry = entries[index];
        if (entry.Directory) Navigate(entry.Path);
        else FileSelected?.Invoke(entry.Path);
    }

    protected override void DrawRow(Frame f, Rect row, int index, Rgb ink)
    {
        var entry = entries[index];
        f.Text(row, entry.Directory ? ">" : " ", ink);
        f.Text(row.SplitLeft(2).Right, entry.Name, ink);
    }
}
