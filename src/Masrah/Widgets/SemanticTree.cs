using System.Text;

namespace Masrah;

public enum Role
{
    Application, Group, Form, Text, Status, Button, TextBox, Checkbox, Switch, RadioGroup, Radio,
    ComboBox, Option, TabList, Tab, List, ListItem, Table, Row, Cell, Tree, TreeItem, Menu, MenuItem,
    Dialog, Slider, SpinButton, Separator, Image, ProgressBar, Document, Custom
}

[Flags]
public enum SemanticState
{
    None = 0, Focused = 1, Selected = 2, Checked = 4, Disabled = 8, Expanded = 16, Invalid = 32,
    Sensitive = 64, Hidden = 128, Busy = 256, ReadOnly = 512, Modal = 1024, MultiSelect = 2048
}

[Flags]
public enum SemanticAction { None = 0, Click = 1, Focus = 2, Edit = 4, Toggle = 8, Select = 16, Expand = 32, Adjust = 64 }

/// <summary>One element of the last completed frame. Bounds are clipped terminal cells.</summary>
public sealed class SemanticNode
{
    private List<SemanticNode>? children;
    internal SemanticNode(string id, Role role, string label, Rect bounds, SemanticState state, SemanticAction actions,
        string? controlId, int? index, string? parentId)
    {
        (Id, Role, Label, Bounds, State, Actions) = (id, role, label, bounds, state, actions);
        (ControlId, Index, ParentId) = (controlId, index, parentId);
    }
    public string Id { get; }
    public Role Role { get; internal set; }
    public string Label { get; internal set; }
    public string? Value { get; internal set; }
    public string? Description { get; internal set; }
    public string? Error { get; internal set; }
    public string? ParentId { get; }
    public string? ControlId { get; }
    public int? Index { get; }
    public Rect Bounds { get; internal set; }
    public SemanticState State { get; internal set; }
    public SemanticAction Actions { get; internal set; }
    public bool Is(SemanticState state) => (State & state) == state;
    public bool Visible => !Bounds.IsEmpty && !Is(SemanticState.Hidden);
    public IReadOnlyList<SemanticNode> Children => children ?? (IReadOnlyList<SemanticNode>)Array.Empty<SemanticNode>();
    internal void Append(SemanticNode child) => (children ??= []).Add(child);
}

/// <summary>Opt-in, owner-loop capture. A saved Root remains a snapshot when the next frame starts.</summary>
public sealed class SemanticTree
{
    private readonly List<SemanticNode> nodes = [];
    private readonly Dictionary<string, SemanticNode> byId = new(StringComparer.Ordinal);
    private Canvas canvas = null!;
    private SemanticNode parent = null!;
    public bool IncludeValues { get; internal set; }
    public SemanticNode Root { get; private set; } = null!;
    public IReadOnlyList<SemanticNode> Nodes => nodes;
    public SemanticNode? Find(string id) => byId.GetValueOrDefault(id);
    public bool HasSensitiveContent { get; private set; }
    internal void Begin(Canvas target)
    {
        nodes.Clear(); byId.Clear(); canvas = target; HasSensitiveContent = false;
        Root = parent = new("$app", Role.Application, "Application", target.Bounds, 0, 0, null, null, null);
        nodes.Add(Root); byId.Add(Root.Id, Root);
    }
    public readonly struct Region : IDisposable
    {
        private readonly SemanticTree? owner;
        private readonly SemanticNode? previous;
        internal Region(SemanticTree tree, SemanticNode node) { owner = tree; previous = tree.parent; tree.parent = node; }
        public void Dispose() { if (owner != null) owner.parent = previous!; }
    }
    public Region Group(string id, string label, Rect area, Role role = Role.Group, SemanticState state = 0)
        => new(this, Add(id, role, label, area, state));

    public SemanticNode Add(string id, Role role, string label, Rect area, SemanticState state = 0,
        SemanticAction actions = 0, string? parentId = null, string? controlId = null, int? index = null,
        string? value = null, string? description = null, string? error = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var container = parentId == null ? parent : byId.TryGetValue(parentId, out var owner) ? owner
            : throw new ArgumentException($"Unknown semantic parent '{parentId}'.");
        state |= container.State & (SemanticState.Disabled | SemanticState.Hidden | SemanticState.Sensitive);
        if (container.Is(SemanticState.Sensitive) || (state & SemanticState.Sensitive) != 0 && role is Role.Text or Role.Status or Role.Cell) label = "[protected]";
        if (error != null) state |= SemanticState.Invalid;
        var node = new SemanticNode(id, role, label, area.Intersect(canvas.Clip), state, actions, controlId, index, container.Id);
        if (!byId.TryAdd(id, node)) throw new ArgumentException($"Duplicate semantic ID: {id}");
        if (node.Is(SemanticState.Sensitive)) HasSensitiveContent = true;
        else
        {
            node.Value = IncludeValues ? value : null;
            node.Description = description;
            node.Error = error;
        }
        nodes.Add(node);
        container.Append(node);
        return node;
    }

    public void Describe(string id, Role role, string label, SemanticState state = 0, SemanticAction? actions = null,
        string? value = null, string? description = null, string? error = null)
    {
        if (Find(id) is not { } node) return;
        node.Role = role;
        if (node.ParentId == null || !byId[node.ParentId].Is(SemanticState.Sensitive)) node.Label = label;
        node.State |= state;
        if (actions != null) node.Actions = actions.Value;
        if (node.Is(SemanticState.Sensitive))
        {
            HasSensitiveContent = true;
            node.Value = node.Description = node.Error = null;
            if (role is Role.Text or Role.Status or Role.Cell) node.Label = "[protected]";
        }
        else
        {
            if (IncludeValues && value != null) node.Value = value;
            if (description != null) node.Description = description;
            if (error != null) { node.State |= SemanticState.Invalid; node.Error = error; }
        }
    }

    internal void Register(string id, Rect area, IControlInput? handler, bool enabled = true, string? group = null)
    {
        var role = handler switch
        {
            TextField or TextInput => Role.TextBox,
            Checkbox => Role.Checkbox,
            Toggle => Role.Switch,
            Tabs => Role.TabList,
            RadioGroup => Role.RadioGroup,
            Select => Role.ComboBox,
            Table => Role.Table,
            TreeView => Role.Tree,
            Menu => Role.Menu,
            ListControl => Role.List,
            Dialog or CommandPalette => Role.Dialog,
            MarkdownView => Role.Document,
            null or Button => Role.Button,
            _ => Role.Custom
        };
        var actions = SemanticAction.Click | SemanticAction.Focus | (role switch
        {
            Role.TextBox => SemanticAction.Edit,
            Role.Checkbox or Role.Switch => SemanticAction.Toggle,
            Role.ComboBox => SemanticAction.Expand,
            _ => SemanticAction.None
        });
        var state = enabled ? SemanticState.None : SemanticState.Disabled;
        if (handler?.Sensitive == true) state |= SemanticState.Sensitive;
        if (handler is Toggle { Value: true } or Checkbox { Value: true }) state |= SemanticState.Checked;
        if (handler is Select { IsOpen: true }) state |= SemanticState.Expanded;
        if (handler is SelectionList { Multiple: true }) state |= SemanticState.MultiSelect;
        var field = handler as FormField;
        var value = !IncludeValues || handler?.Sensitive == true ? null : handler is TextField editor ? editor.Text : field?.UntypedValue?.ToString();
        string? parentId = null;
        if (group != null && parent == Root)
        {
            parentId = "$group:" + group;
            if (!byId.ContainsKey(parentId)) Add(parentId, Role.Group, group, canvas.Bounds);
        }
        Add(id, role, field?.Caption ?? id, area, state, actions, parentId, id, value: value, error: field?.Error);
    }

    internal void Complete(string? focused, string? modal)
    {
        if (parent != Root) throw new InvalidOperationException("Undisposed semantic region.");
        // A parent may be marked sensitive or disabled after its children draw.
        foreach (var child in nodes)
        {
            if (child.ParentId == null) continue;
            var ancestor = byId[child.ParentId];
            child.State |= ancestor.State & (SemanticState.Sensitive | SemanticState.Disabled | SemanticState.Hidden);
            if (ancestor.Is(SemanticState.Sensitive))
            {
                child.Label = "[protected]";
                child.Value = child.Description = child.Error = null;
            }
        }
        if (focused != null && Find(focused) is { } target) target.State |= SemanticState.Focused;
        if (modal == null || Find(modal) is not { } active) return;
        active.State |= SemanticState.Modal;
        var path = new HashSet<string>(StringComparer.Ordinal);
        for (var n = active; n != null; n = n.ParentId == null ? null : Find(n.ParentId)) path.Add(n.Id);
        foreach (var node in nodes)
        {
            if (path.Contains(node.Id)) continue;
            var owner = byId[node.ParentId!];
            if (owner.Is(SemanticState.Hidden) || owner != active && path.Contains(owner.Id)) node.State |= SemanticState.Hidden;
        }
    }
    public void Validate()
    {
        foreach (var node in nodes)
        {
            if (node.Actions != 0 && string.IsNullOrWhiteSpace(node.Label)) throw new InvalidOperationException($"Missing label: {node.Id}");
            if (node.ControlId != null && !byId.ContainsKey(node.ControlId)) throw new InvalidOperationException($"Missing input owner: {node.Id}");
        }
    }
    public string Outline(bool values = false)
    {
        if (nodes.Count == 0) return string.Empty;
        var text = new StringBuilder();
        void Visit(SemanticNode n, int level)
        {
            if (!n.Visible) return;
            text.Append(' ', level * 2).Append(n.Role).Append('#').Append(DisplayText.Sanitize(n.Id)).Append("  ").Append(DisplayText.Sanitize(n.Label));
            if (n.State != 0) text.Append(" [").Append(n.State).Append(']');
            text.Append(" @").Append(n.Bounds.X).Append(',').Append(n.Bounds.Y).Append(' ')
                .Append(n.Bounds.Width).Append('x').Append(n.Bounds.Height);
            if (values && n.Value != null) text.Append(" = ").Append(DisplayText.Sanitize(n.Value));
            text.AppendLine();
            foreach (var child in n.Children) Visit(child, level + 1);
        }
        Visit(Root, 0);
        return text.ToString();
    }
    /// <summary>Plain, reading-order announcements. Never includes input values.</summary>
    public IEnumerable<string> Announcements()
    {
        foreach (var n in nodes)
        {
            if (!n.Visible || n == Root) continue;
            var state = n.State;
            var line = $"{n.Role}: {DisplayText.Sanitize(n.Label)}";
            if (n.Role is Role.Checkbox or Role.Switch && !n.Is(SemanticState.Checked)) line += " (unchecked)";
            if (state != 0) line += $" ({state})";
            if (n.Description != null) line += ". " + DisplayText.Sanitize(n.Description);
            if (n.Error != null) line += ". " + DisplayText.Sanitize(n.Error);
            yield return line;
        }
    }
}

public sealed partial class Stage
{
    private SemanticTree? inspectorTree;
    public Stage WithSemantics(bool includeValues = false)
    {
        inspectorTree = null;
        Input.Semantics ??= new();
        Input.Semantics.IncludeValues = includeValues;
        Invalidate();
        return this;
    }
}

public sealed partial class Frame
{
    public SemanticTree? Semantics => Input.Semantics;
    public SemanticTree.Region Region(string id, string label, Rect bounds, Role role = Role.Group, SemanticState state = 0)
        => Semantics?.Group(id, label, bounds, role, state) ?? default;

    public void Announce(string id, Rect area, string text, Rgb? ink = null)
    {
        Text(area, text, ink);
        Semantics?.Add(id, Role.Status, text, area.Row(0));
    }
}
