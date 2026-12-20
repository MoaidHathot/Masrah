namespace Masrah;

/// <summary>Optional application shell. Pages retain the full Frame and receive their content bounds.</summary>
public sealed class MasrahApp
{
    private sealed record Page(string Id, string Label, Action<Frame, Rect> Draw, string? Focus);
    private readonly List<Page> pages = [];
    private readonly List<Command> commands = [];
    private readonly Stage stage = Stage.Create();
    private string title = "Masrah";
    private string? notice;
    private int selected;
    private bool focus, footer = true;
    private CommandMap? map;
    private CommandPalette? palette;
    private Func<string?>? restore;
    private Action<string>? save;

    private MasrahApp() { }
    public static MasrahApp Create() => new();
    public string? CurrentPage => pages.Count == 0 ? null : pages[selected].Id;
    public MasrahApp Title(string value) { title = value; stage.Invalidate(); return this; }
    public MasrahApp Theme(params Theme[] themes) { stage.WithThemes(themes); stage.Invalidate(); return this; }
    public MasrahApp StatusBar(bool visible = true) { footer = visible; stage.Invalidate(); return this; }
    public MasrahApp PageView(string id, string label, Action<Frame, Rect> draw, string? initialFocus = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(draw);
        if (map != null) throw new InvalidOperationException("The shell is already built.");
        if (pages.Exists(p => p.Id == id)) throw new ArgumentException("Duplicate page ID.", nameof(id));
        pages.Add(new(id, label, draw, initialFocus));
        return this;
    }

    public MasrahApp Commands(params Command[] items)
    {
        if (map != null) throw new InvalidOperationException("The shell is already built.");
        commands.AddRange(items);
        return this;
    }

    public MasrahApp RememberNavigation(Func<string?> load, Action<string> store)
    {
        if (map != null) throw new InvalidOperationException("The shell is already built.");
        (restore, save) = (load, store);
        return this;
    }

    public void Notify(string message) { notice = message; stage.Invalidate(); }
    public void Navigate(string id)
    {
        var index = pages.FindIndex(p => p.Id == id);
        if (index < 0) throw new ArgumentException("Unknown page.", nameof(id));
        selected = index;
        focus = true;
        stage.Invalidate();
        save?.Invoke(id);
    }

    public Stage Build()
    {
        if (map != null) return stage;
        if (pages.Count == 0) throw new InvalidOperationException("Register at least one page.");
        if (restore?.Invoke() is { } id) selected = Math.Max(0, pages.FindIndex(p => p.Id == id));
        focus = true;
        var list = new List<Command>
        {
            Command.Create("app.help", "Commands", () => palette!.Open()).Shortcut("F1"),
            Command.Create("app.next", "Next page", () => Navigate(pages[(selected + 1) % pages.Count].Id)).Shortcut("F6"),
            Command.Create("app.theme", "Theme", stage.NextTheme).Shortcut("F4")
        };
        list.AddRange(commands);
        foreach (var page in pages) list.Add(Command.Create("app.page." + page.Id, page.Label, () => Navigate(page.Id)));
        map = new CommandMap([.. list]);
        palette = new CommandPalette("app.palette", [.. list.Skip(1)]);
        return stage.Draw(Draw);
    }

    public Task<int> RunAsync(CancellationToken cancellationToken = default) => Build().RunAsync(cancellationToken);

    private void Draw(Frame frame)
    {
        frame.UseCommands(map!);
        var bounds = frame.Bounds;
        var body = bounds.Row(1, bounds.Height - (footer ? 2 : 1));
        if (bounds.Width >= 72 && body.Height >= pages.Count)
        {
            var (rail, content) = body.SplitLeft(21, 1);
            body = content;
            for (int i = 0; i < pages.Count; i++)
            {
                var page = pages[i];
                var row = rail.Row(i);
                if (frame.Control("app.nav." + page.Id, row).Activated) Navigate(page.Id);
                frame.Text(row, page.Label, i == selected ? frame.Theme.Primary : frame.Theme.Muted,
                    i == selected ? CellStyle.Bold : CellStyle.None);
            }
        }
        var current = pages[selected];
        frame.Text(bounds.Row(0), $"{title} / {current.Label}", frame.Theme.Accent, CellStyle.Bold);
        if (focus && current.Focus != null) frame.Input.Focus(current.Focus);
        focus = false;
        if (!body.IsEmpty)
        {
            frame.Canvas.PushClip(body);
            try { current.Draw(frame, body); }
            finally { frame.Canvas.PopClip(); }
        }
        if (footer && bounds.Height > 1) frame.ShortcutBar(bounds.Row(bounds.Height - 1), map!);
        if (notice != null) { frame.Notify(notice); notice = null; }
        frame.Center(palette!);
    }
}
