namespace Masrah.Testing;

public sealed partial class StageTest
{
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(2);
    public TimeSpan Elapsed => time;
    private string? failureDirectory;
    private Action<Stream, Canvas>? failureImage;
    /// <summary>Save an ANSI screenshot and tree on locator failures. Optionally add a raster encoder.</summary>
    public StageTest CaptureFailures(string directory, Action<Stream, Canvas>? writePng = null)
    {
        failureDirectory = Path.GetFullPath(directory); failureImage = writePng; return this;
    }
    internal InvalidOperationException LocatorFailure(string detail)
    {
        var outline = Tree.Outline();
        if (failureDirectory != null && !Tree.HasSensitiveContent)
        {
            try
            {
                Directory.CreateDirectory(failureDirectory);
                var name = Path.Combine(failureDirectory, Guid.NewGuid().ToString("N"));
                File.WriteAllText(name + ".ansi", Canvas.ToAnsi());
                File.WriteAllText(name + ".tree.txt", outline);
                if (failureImage != null) { using var stream = File.Create(name + ".png"); failureImage(stream, Canvas); }
                detail += $" Artifacts: {name}.*";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { detail += $" Artifact error: {ex.Message}"; }
        }
        return new InvalidOperationException(detail + Environment.NewLine + outline);
    }
    public Locator GetByRole(Role role, string? label = null) => new(this, role, label);
    public Locator GetByLabel(string label) => new(this, label: label);
    public Locator GetByText(string text, bool exact = false) => new(this, label: text, substring: !exact);
    public Locator GetById(string id) => new(this, id: id);
    public Locator Locate(Role? role = null, string? label = null, string? id = null) => new(this, role, label, id);
    internal void Step(TimeSpan delta) => Advance(delta);
}

/// <summary>A live query, not a stored screen coordinate. Each action resolves against the current tree.</summary>
public sealed class Locator
{
    private readonly StageTest app;
    private readonly Role? role;
    private readonly string? label, id;
    private readonly bool substring;
    private Locator? scope;
    private int? nth;
    private string? value;
    internal Locator(StageTest app, Role? role = null, string? label = null, string? id = null, bool substring = false)
    {
        if (role == null && label == null && id == null) throw new ArgumentException("Supply a selector.");
        (this.app, this.role, this.label, this.id, this.substring) = (app, role, label, id, substring);
    }
    public Locator Within(Locator ancestor)
    {
        if (ancestor.app != app) throw new ArgumentException("Locators must refer to the same application.");
        var copy = (Locator)MemberwiseClone(); copy.scope = ancestor; return copy;
    }
    public Locator Nth(int index) { var copy = (Locator)MemberwiseClone(); copy.nth = index; return copy; }
    public Locator WithValue(string text) { var copy = (Locator)MemberwiseClone(); copy.value = text; return copy; }
    public Locator GetByRole(Role kind, string? name = null) => app.GetByRole(kind, name).Within(this);
    public Locator GetByText(string text, bool exact = false) => app.GetByText(text, exact).Within(this);
    public Locator GetByLabel(string name) => app.GetByLabel(name).Within(this);
    public override string ToString() => $"{role?.ToString() ?? "*"}#{id ?? "*"} '{label ?? "*"}'";
    private InvalidOperationException Failure(string message) => app.LocatorFailure($"{this}: {message}");
    public IReadOnlyList<SemanticNode> All()
    {
        var tree = app.Tree;
        var list = new List<SemanticNode>();
        SemanticNode? owner = null;
        if (scope != null)
        {
            var matches = scope.All();
            if (matches.Count > 1) throw scope.Failure($"Ambiguous parent ({matches.Count} matches).");
            if (matches.Count == 0) return list;
            owner = matches[0];
        }
        foreach (var n in tree.Nodes)
        {
            if (!n.Visible || role != null && n.Role != role || id != null && n.Id != id) continue;
            if (value != null && n.Value != value) continue;
            if (label != null && !(substring ? n.Label.Contains(label, StringComparison.OrdinalIgnoreCase) : n.Label.Equals(label, StringComparison.OrdinalIgnoreCase))) continue;
            if (owner != null)
            {
                var parent = n.ParentId;
                while (parent != null && parent != owner.Id) parent = tree.Find(parent)?.ParentId;
                if (parent == null) continue;
            }
            list.Add(n);
        }
        if (nth is not int index) return list;
        if (index < 0) index += list.Count;
        return (uint)index < list.Count ? [list[index]] : [];
    }
    public int Count => All().Count;
    public SemanticNode Node => Resolve(n => true, "visible");
    private SemanticNode? One()
    {
        var matches = All();
        if (matches.Count > 1) throw Failure($"Ambiguous: {matches.Count} matches. Use Within or Nth.");
        return matches.Count == 1 ? matches[0] : null;
    }
    // Synchronous assertions advance only virtual time. Async assertions also yield to real producers.
    private void Until(Func<bool> test, string expected)
    {
        var start = app.Elapsed;
        while (!test())
        {
            var left = app.Timeout - (app.Elapsed - start);
            if (left <= TimeSpan.Zero || app.Stage.QuitRequested) throw Failure($"Expected {expected}; saw {Count} matches after {app.Elapsed - start}.");
            app.Step(left < 16.Milliseconds() ? left : 16.Milliseconds());
        }
    }
    private SemanticNode Resolve(Func<SemanticNode, bool> check, string expected)
    {
        SemanticNode? result = null;
        Until(() => (result = One()) != null && check(result), expected);
        return result!;
    }
    public async Task<SemanticNode> WaitForAsync(Func<SemanticNode, bool>? check = null, TimeSpan? timeout = null, CancellationToken token = default)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var last = TimeSpan.Zero;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (One() is { } node && (check == null || check(node))) return node;
            if (clock.Elapsed >= (timeout ?? app.Timeout) || app.Stage.QuitRequested) throw Failure("Timed out waiting for the expected state.");
            await Task.Delay(10, token).ConfigureAwait(false);
            var now = clock.Elapsed;
            app.Step(now - last); last = now;
        }
    }
    private (int X, int Y)? Hit(SemanticNode node)
    {
        if (node.ControlId == null || node.Is(SemanticState.Disabled) || (node.Actions & SemanticAction.Click) == 0) return null;
        var c = app.Canvas;
        bool Matches(int x, int y) => c.HitTest(x, y, out var index) == node.ControlId && (node.Index == null || node.Index == index);
        var rect = node.Bounds;
        var cx = rect.X + rect.Width / 2; var cy = rect.Y + rect.Height / 2;
        if (Matches(cx, cy)) return (cx, cy);
        foreach (var region in c.Hotspots)
        {
            if (region.Id != node.ControlId) continue;
            var clip = rect.Intersect(region.Area);
            for (var y = clip.Y; y < clip.Bottom; y++)
                for (var x = clip.X; x < clip.Right; x++) if (Matches(x, y)) return (x, y);
        }
        return null;
    }
    public void Click()
    {
        (int X, int Y)? hit = null;
        Resolve(n => (hit = Hit(n)) != null, "one enabled, unobscured input target");
        app.ClickAt(hit!.Value.X, hit.Value.Y);
        if (!app.Stage.QuitRequested) app.Render(new MouseInput(MouseKind.Release, 0, hit.Value.X, hit.Value.Y));
    }
    public void DoubleClick() { Click(); Click(); }
    public async Task ClickAsync(CancellationToken token = default)
    {
        await WaitForAsync(n => Hit(n) != null, token: token).ConfigureAwait(false);
        Click();
    }
    public void Focus()
    {
        var target = Resolve(n => n.ControlId != null && !n.Is(SemanticState.Disabled), "focusable target");
        app.Stage.Input.Focus(target.ControlId!); app.Render();
        app.ExpectFocused(target.ControlId!);
    }
    public void Press(ConsoleKey key, ConsoleModifiers modifiers = 0) { Focus(); app.Key(key, modifiers: modifiers); }
    public void Type(string text) { Focus(); app.Type(text); }
    public void Fill(string text)
    {
        if ((Node.Actions & SemanticAction.Edit) == 0) throw Failure("Not an editable field.");
        Focus();
        app.Render(new KeyInput(ConsoleKey.A, '\x01', ConsoleModifiers.Control), new KeyInput(ConsoleKey.Delete), new PasteInput(text));
    }
    public void Check() => Ensure(SemanticState.Checked, SemanticAction.Toggle, true);
    public void Uncheck() => Ensure(SemanticState.Checked, SemanticAction.Toggle, false);
    public void Select() => Ensure(SemanticState.Selected, SemanticAction.Select, true);
    private void Ensure(SemanticState state, SemanticAction action, bool wanted)
    {
        var node = Node;
        if ((node.Actions & action) == 0) throw Failure($"Does not support {action}.");
        if (node.Is(state) == wanted) return;
        Click();
        if (node.Role == Role.Option && node.ParentId != null && app.Tree.Find(node.ParentId)?.Is(SemanticState.Expanded) != true) return;
        ExpectState(state, wanted);
    }
    public void Select(string option)
    {
        var owner = Node;
        if (owner.Role == Role.ComboBox && !owner.Is(SemanticState.Expanded) && owner.Value == option) return;
        if (owner.Role == Role.ComboBox && !owner.Is(SemanticState.Expanded)) Click();
        var kind = owner.Role switch { Role.ComboBox => Role.Option, Role.TabList => Role.Tab, Role.RadioGroup => Role.Radio, Role.Table => Role.Row, _ => Role.ListItem };
        var child = GetByRole(kind, option);
        if (kind == Role.Option) child.Click(); else child.Select();
    }
    public void ExpectVisible() => ExpectCount(1);
    public void ExpectHidden() => ExpectCount(0);
    public void ExpectCount(int count) => Until(() => Count == count, $"{count} matches");
    public void ExpectState(SemanticState state, bool set = true) => Resolve(n => n.Is(state) == set, $"{state}={set}");
    public void ExpectEnabled() => ExpectState(SemanticState.Disabled, false);
    public void ExpectDisabled() => ExpectState(SemanticState.Disabled);
    public void ExpectChecked(bool value = true) => ExpectState(SemanticState.Checked, value);
    public void ExpectSelected(bool value = true) => ExpectState(SemanticState.Selected, value);
    public void ExpectFocused() => ExpectState(SemanticState.Focused);
    public void ExpectText(string value) => Resolve(n => n.Label == value || n.Value == value, "matching text or value");
    public void ExpectStyle(CellStyle style, Rgb? foreground = null, Rgb? background = null)
    {
        Resolve(n =>
        {
            var area = n.Bounds;
            for (var y = area.Y; y < area.Bottom; y++)
                for (var x = area.X; x < area.Right; x++)
                {
                    var c = app.Canvas[x, y];
                    if ((c.Style & style) != style || foreground != null && c.Foreground != foreground || background != null && c.Background != background) return false;
                }
            return true;
        }, $"style {style}");
    }
}
