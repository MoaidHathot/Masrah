using System.Text;

namespace Masrah.Examples;

/// <summary>Read-only local Git review. Session annotations live in memory until explicitly exported.</summary>
public sealed partial class Patchwork : Scene, IControlInput
{
    private const string Commits = "history", Files = "files", Diff = "patch";
    private const int ActionBase = 1_000_000;
    private const int ReviewBase = 2_000_000;
    private enum Edit { None, Search, Note, Report, Help, FindFile, FindLine }
    private readonly IReviewSource source;
    private readonly Operation<int, History> refresh;
    private readonly Operation<string, ChangedFile[]> changes;
    private readonly Operation<(string Revision, string File), PatchLine[]> patch;
    private readonly HashSet<string> pins = [], reviewed = [];
    private readonly Dictionary<string, string> notes = [];
    private readonly CommandMap commands;
    private readonly CommandPalette palette;
    private readonly TextField field = new(1000);
    private readonly List<Revision> visible = [];
    private History history;
    private string? revisionId;
    private string? initialError, searchOrigin;
    private (string Revision, string Path)? fileKey;
    private ChangedFile[] files = [];
    private PatchLine[] lines = [];
    private int selection, file, scroll, horizontal, historyTop, filesTop;
    private int historyPage = 8, filesPage = 4, linePage = 10;
    private string query = "", before = "", status = "Select a commit, then Enter to explore its files.  ?  Keyboard guide";
    private readonly List<int> hits = [];
    private string lineQuery = "";
    private int picked;
    private Edit editing;
    private bool onlyPins, pendingOnly, expanded, refreshing;
    private string pane => Stage.Input.Focused is Files or Diff ? Stage.Input.Focused : Commits;
    public Revision? Current => visible.Count == 0 ? null : visible[selection];
    public ChangedFile? CurrentFile => (uint)file < files.Length ? files[file] : null;
    public int VisibleCount => visible.Count;
    public int ReviewCount => reviewed.Count;
    public int TopLine => scroll;
    public string Query => query;
    public bool Editing => editing is not (Edit.None or Edit.Help);
    public bool CapturesInput => editing != Edit.None;
    public bool Sensitive => editing is Edit.Note or Edit.Report;
    public Patchwork() : this(new SampleRepository(), null) { }
    private Patchwork(IReviewSource source, History? initial)
    {
        this.source = source;
        history = initial ?? source.ReadAsync(default).GetAwaiter().GetResult(); // synchronous in-memory fixture only
        refresh = new((_, _, token) => source.ReadAsync(token));
        changes = new((id, _, token) => source.FilesAsync(id, token));
        patch = new((key, _, token) => source.PatchAsync(key.Revision, key.File, token));
        commands = new(
            Command.Create("search", "Search commits", () => Open(Edit.Search)).Shortcut("F4"),
            Command.Create("review", "Toggle reviewed", Review).Shortcut("V").When(() => Current != null),
            Command.Create("pin", "Bookmark", Pin).Shortcut("B").When(() => Current != null),
            Command.Create("note", "Annotate", () => Open(Edit.Note)).Shortcut("A").When(() => Current != null),
            Command.Create("zoom", "Focus patch", Zoom).Shortcut("Z"),
            Command.Create("todo", "Pending only", () => { pendingOnly = !pendingOnly; Filter(); }).Shortcut("U"),
            Command.Create("bookmarks", "Bookmarked only", () => { onlyPins = !onlyPins; Filter(); }).Shortcut("P"),
            Command.Create("export", "Export Markdown", () => Open(Edit.Report)).Shortcut("E"),
            Command.Create("reload", "Refresh", () => { refreshing = true; }).Shortcut("R"),
            Command.Create("keys", "Keyboard guide", () => Open(Edit.Help)).Shortcut("F6"),
            Command.Create("commands", "Command palette", OpenCommands).Shortcut("F3"),
            Command.Create("file", "Jump to changed file", () => Open(Edit.FindFile)).Shortcut("F").When(() => files.Length > 0),
            Command.Create("line", "Find text in patch", () => Open(Edit.FindLine)).Shortcut("Ctrl+F").When(() => lines.Length > 0));
        palette = commands.Palette("command-palette");
        Filter();
    }
    public static async Task<Patchwork> OpenAsync(IReviewSource source, CancellationToken token = default)
    {
        var snapshot = await source.ReadAsync(token);
        var scene = new Patchwork(source, snapshot);
        if (scene.Current is { } revision)
        {
            scene.revisionId = revision.Id;
            try
            {
                scene.files = await source.FilesAsync(revision.Id, token);
                if (scene.CurrentFile is { Binary: false } change)
                {
                    scene.fileKey = (revision.Id, change.Path);
                    scene.lines = await source.PatchAsync(revision.Id, change.Path, token);
                }
            }
            catch (IOException e) { scene.initialError = e.Message; }
        }
        return scene;
    }
    public override void Enter() => Stage.Input.Focus(Commits);
    public override void Leave()
    {
        changes.Cancel(); patch.Cancel(); refresh.Cancel();
        revisionId = null; fileKey = null; editing = Edit.None; palette.Close();
    }
    private void OpenCommands() => palette.Open();
    private void Filter()
    {
        var id = Current?.Id;
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        visible.Clear();
        foreach (var r in history.Commits)
        {
            if (onlyPins && !pins.Contains(r.Id) || pendingOnly && reviewed.Contains(r.Id)) continue;
            var match = true;
            foreach (var term in terms)
                if (!(r.Title.Contains(term, StringComparison.OrdinalIgnoreCase) || r.Author.Contains(term, StringComparison.OrdinalIgnoreCase) || r.Id.StartsWith(term, StringComparison.OrdinalIgnoreCase))) { match = false; break; }
            if (match) visible.Add(r);
        }
        selection = Math.Max(0, visible.FindIndex(item => item.Id == id));
    }
    private void Pin()
    {
        if (Current is not { } r) return;
        if (!pins.Add(r.Id)) pins.Remove(r.Id);
        status = pins.Contains(r.Id) ? "Bookmarked. P shows just bookmarks." : "Bookmark removed.";
        if (onlyPins) Filter();
    }
    private void Review()
    {
        if (Current is not { } r) return;
        if (!reviewed.Add(r.Id)) reviewed.Remove(r.Id);
        status = reviewed.Contains(r.Id) ? "Reviewed. U shows pending commits. E exports your review." : "Returned to the review queue.";
        if (pendingOnly) Filter();
    }
    private void Zoom()
    {
        expanded = !expanded;
        Stage.Input.Focus(expanded ? Diff : Files);
    }
    private void Open(Edit mode)
    {
        editing = mode;
        before = query;
        searchOrigin = Current?.Id;
        field.Set(mode switch { Edit.Note when Current != null => notes.GetValueOrDefault(Current.Id, ""), Edit.Report => "review.md", Edit.Search => query, Edit.FindLine => lineQuery, _ => "" });
        field.SelectAll();
        if (mode is Edit.FindFile or Edit.FindLine) MatchItems();
    }
    private void MatchItems()
    {
        picked = 0; hits.Clear();
        var length = editing == Edit.FindFile ? files.Length : lines.Length;
        for (var i = 0; i < length; i++)
        {
            var value = editing == Edit.FindFile ? files[i].Path : lines[i].Text;
            if (value.Contains(field.Text, StringComparison.OrdinalIgnoreCase)) hits.Add(i);
        }
    }
    private void Close(bool save)
    {
        if (save && editing is Edit.FindFile or Edit.FindLine)
        {
            if (hits.Count == 0) return;
            var index = hits[picked];
            if (editing == Edit.FindFile) { file = index; expanded = false; }
            else { scroll = index; lineQuery = field.Text; horizontal = 0; }
            focusAfter = Diff;
        }
        if (editing == Edit.Search)
        {
            query = save ? field.Text : before;
            Filter();
            if (!save) selection = Math.Max(0, visible.FindIndex(item => item.Id == searchOrigin));
        }
        if (save && editing == Edit.Note && Current is { } item)
        {
            if (field.IsEmpty) notes.Remove(item.Id); else notes[item.Id] = field.Text.Trim();
            status = field.IsEmpty ? "Note removed." : "Note saved for this session. E exports Markdown.";
        }
        if (save && editing == Edit.Report)
        {
            if (!Stage.Live) status = "Export is available during a live session.";
            else try
                {
                    if (!field.Text.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Choose a new .md filename.");
                    using var fileStream = new FileStream(field.Text, FileMode.CreateNew, FileAccess.Write);
                    using var output = new StreamWriter(fileStream);
                    output.Write(Report());
                    status = "Exported " + field.Text;
                }
                catch (Exception e) when (e is ArgumentException or UnauthorizedAccessException or IOException or NotSupportedException) { status = DisplayText.Sanitize(e.Message); }
        }
        editing = Edit.None;
    }
    public string Report()
    {
        static string Escape(string value) => System.Net.WebUtility.HtmlEncode(value).Replace("[", "\\[").Replace("]", "\\]").Replace("`", "\\`");
        var report = new StringBuilder($"# Review: {Escape(history.Name)} / {Escape(history.Branch)}\n\n");
        foreach (var item in history.Commits)
        {
            var check = reviewed.Contains(item.Id) ? "x" : " ";
            report.AppendLine($"- [{check}] `{item.Id[..8]}` {Escape(item.Title)} • {Escape(item.Author)}{(pins.Contains(item.Id) ? " **Pinned**" : "")}");
            if (notes.TryGetValue(item.Id, out var note)) report.AppendLine($"  - {Escape(note)}");
        }
        return report.ToString();
    }
    private History? received;
    private string? focusAfter;
    private void Load(Frame f)
    {
        if (refreshing) { refreshing = false; _ = refresh.Start(0, f); }
        if (!CapturesInput && refresh.Result is { } fresh && fresh != received)
        {
            received = history = fresh;
            revisionId = null;
            Filter();
            status = "Refreshed from local history.";
        }
        var revision = Current?.Id;
        if (revision != revisionId)
        {
            initialError = null;
            revisionId = revision;
            fileKey = null;
            files = []; lines = [];
            file = filesTop = scroll = horizontal = 0;
            if (revision != null) _ = changes.Start(revision, f);
            else changes.Cancel();
        }
        if (revision == null) return;
        if (changes.Result is { } loaded) files = loaded;
        if (CurrentFile is not { } selected) return;
        if (fileKey != (revision, selected.Path))
        {
            initialError = null;
            fileKey = (revision, selected.Path);
            scroll = horizontal = 0; lines = []; lineQuery = "";
            if (!selected.Binary) _ = patch.Start((revision, selected.Path), f);
            else patch.Cancel();
        }
        if (!selected.Binary && patch.Result is { } diff) lines = diff;
    }
    private void Move(int delta)
    {
        static int Limit(int index, int n, int amount) => (int)Math.Clamp((long)index + amount, 0, Math.Max(0, n - 1));
        switch (pane)
        {
            case Commits: selection = Limit(selection, visible.Count, delta); break;
            case Files: file = Limit(file, files.Length, delta); break;
            default: scroll = Limit(scroll, lines.Length, delta); break;
        }
    }
    private void SelectPane(string id) { expanded = false; Stage.Input.Focus(id); }
    private void Hunk(bool previous)
    {
        Stage.Input.Focus(Diff);
        for (var j = scroll + (previous ? -1 : 1); (uint)j < lines.Length; j += previous ? -1 : 1)
            if (lines[j].Kind == '@') { scroll = j; return; }
        status = previous ? "First hunk." : "Last hunk.";
    }
    private void FindAgain(int direction)
    {
        if (lineQuery.Length == 0) { Open(Edit.FindLine); return; }
        for (var step = 1; step <= lines.Length; step++)
        {
            var i = (scroll + step * direction + lines.Length) % lines.Length;
            if (!lines[i].Text.Contains(lineQuery, StringComparison.OrdinalIgnoreCase)) continue;
            scroll = i; Stage.Input.Focus(Diff); return;
        }
    }
    public override void OnKey(KeyInput key) { if (key.Key == ConsoleKey.Q) Stage.Quit(); }
    public bool Handle(InputEvent input, ControlContext context)
    {
        if (editing != Edit.None)
        {
            if (input is KeyInput { Key: ConsoleKey.Escape }) Close(false);
            else if (input is KeyInput { Key: ConsoleKey.Enter }) Close(true);
            else if (editing == Edit.Help) { if (input is KeyInput or MouseInput { Kind: MouseKind.Press }) Close(false); }
            else if (editing is Edit.FindFile or Edit.FindLine && input is KeyInput { Key: ConsoleKey.UpArrow or ConsoleKey.DownArrow } move)
                picked = Math.Clamp(picked + (move.Key == ConsoleKey.UpArrow ? -1 : 1), 0, Math.Max(0, hits.Count - 1));
            else if (input is KeyInput or PasteInput)
            {
                ((IControlInput)field).Handle(input, context);
                if (editing == Edit.Search) { query = field.Text; Filter(); }
                if (editing is Edit.FindFile or Edit.FindLine) MatchItems();
            }
            return true;
        }
        if (input is MouseInput m)
        {
            if (m.Kind is MouseKind.WheelUp or MouseKind.WheelDown)
            {
                if (Stage.Input.Hovered is { } id) Stage.Input.Focus(id);
                Move(m.Kind == MouseKind.WheelDown ? 3 : -3); return true;
            }
            if (m.Kind != MouseKind.Press || !context.Hit || m.Button != 0) return false;
            if (context.Index >= ReviewBase)
            {
                var index = context.Index - ReviewBase;
                if ((uint)index < visible.Count) { selection = index; Review(); }
            }
            else if (context.Index >= ActionBase) commands.Commands[context.Index - ActionBase].TryExecute();
            else if (pane == Commits && (uint)context.Index < visible.Count) selection = context.Index;
            else if (pane == Files && (uint)context.Index < files.Length) file = context.Index;
            return true;
        }
        if (input is not KeyInput k) return false;
        if (k.Char == '/') { Open(Edit.Search); return true; }
        if (k.Char == '?') { Open(Edit.Help); return true; }
        if (k.Char is '[' or ']' && lines.Length != 0) { FindAgain(k.Char == ']' ? 1 : -1); return true; }
        var page = pane switch { Commits => historyPage, Files => filesPage, _ => linePage };
        switch (k.Key)
        {
            case ConsoleKey.UpArrow or ConsoleKey.K: Move(-1); break;
            case ConsoleKey.DownArrow or ConsoleKey.J: Move(1); break;
            case ConsoleKey.PageUp: Move(-page); break;
            case ConsoleKey.PageDown: Move(page); break;
            case ConsoleKey.G when k.Shift: case ConsoleKey.End: Move(int.MaxValue); break;
            case ConsoleKey.G or ConsoleKey.Home: Move(int.MinValue); break;
            case ConsoleKey.D1: SelectPane(Commits); break;
            case ConsoleKey.D2: SelectPane(Files); break;
            case ConsoleKey.D3: SelectPane(Diff); break;
            case ConsoleKey.RightArrow when pane == Diff: horizontal += 8; break;
            case ConsoleKey.LeftArrow when pane == Diff && horizontal > 0: horizontal = Math.Max(0, horizontal - 8); break;
            case ConsoleKey.H or ConsoleKey.LeftArrow: SelectPane(pane == Diff ? Files : Commits); break;
            case ConsoleKey.Enter when pane == Diff: Zoom(); break;
            case ConsoleKey.L or ConsoleKey.RightArrow or ConsoleKey.Enter: SelectPane(pane == Commits ? Files : Diff); break;
            case ConsoleKey.Spacebar: Review(); break;
            case ConsoleKey.N: Hunk(k.Shift); break;
            case ConsoleKey.Escape when expanded: Zoom(); break;
            case ConsoleKey.Escape when query.Length != 0 || onlyPins || pendingOnly:
            case ConsoleKey.Backspace: query = ""; onlyPins = pendingOnly = false; Filter(); break;
            default: return false;
        }
        return true;
    }
}
