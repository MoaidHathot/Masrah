using Masrah.Globalization;
using Masrah.Markdown;

namespace Masrah.Documents;

public enum DiagnosticLevel { Hint, Warning, Error }
public readonly record struct Diagnostic(int Offset, int Length, string Message, DiagnosticLevel Level = DiagnosticLevel.Error);
public readonly record struct Fold(int FirstLine, int LastLine);
public sealed record EditorAnalysis(IReadOnlyList<Diagnostic> Diagnostics, IReadOnlyList<Fold> Folds);
public interface ILanguageService
{
    ValueTask<EditorAnalysis> AnalyzeAsync(TextSnapshot snapshot, CancellationToken token);
    ValueTask<IReadOnlyList<string>> CompleteAsync(TextSnapshot snapshot, int offset, CancellationToken token);
}

/// <summary>Source widget over a persistent buffer. All line numbers and offsets are zero-based.
/// Worker results are revision-checked on the owner loop. A highlighter must preserve the text.</summary>
public sealed class CodeEditor : Control, IDisposable
{
    private readonly VirtualFlow<int> flow;
    private readonly SortedDictionary<int, int> folded = [];
    private readonly SortedSet<int> extra = [];
    private readonly ResourceCache<int, TextLayout> rows = new(new(4 << 20));
    private readonly List<(int Line, Rect Area, TextLayout Layout)> visible = [];
    private int[]? projection;
    private bool follow = true;
    private int width, gutter;
    private Theme theme = MarkdownThemes.GitHubDark;
    private TextWrapping wrapping;
    private int? preferred;
    private int choice;
    private bool dragging;
    private CancellationTokenSource? completionStop, analysisStop;
    private Task<IReadOnlyList<string>>? completing;
    private Task<EditorAnalysis>? analyzing;
    private IReadOnlyList<string> choices = [];
    private TextField? find, replacement;
    private Action? wake;
    private int completionOffset;
    private bool analyze;
    private double analyzeAt;
    private Func<int, string, IEnumerable<LayoutSpan>>? highlight;
    private ILanguageService? language;
    public override bool Editing => !ReadOnly || find != null;
    public override bool CapturesPointer => true;
    public override bool AcceptsTab => !ReadOnly;
    public override bool HandlesCopy => Caret.SelectionLength != 0 && CopyRequested != null;
    public event Action<string>? CopyRequested;
    public override int Height => 18;
    public override int Width => 80;
    public TextBuffer Buffer { get; }
    public DocumentCursor Caret { get; }
    public bool ReadOnly { get; set; }
    public bool Minimap { get; set; }
    public bool IndentGuides { get; set; } = true;
    public int TabSize { get; init; } = 4;
    public Func<int, string, IEnumerable<LayoutSpan>>? Highlight
    {
        get => highlight;
        set { highlight = value; InvalidateStyles(); }
    }
    public Func<int, Rgb?>? LineBackground { get; set; }
    public ILanguageService? Language
    {
        get => language;
        set { language = value; CancelJobs(); analyze = value != null; analyzeAt = 0; wake?.Invoke(); }
    }
    public EditorAnalysis Analysis { get; set; } = new([], []);
    public string? Message { get; private set; }
    public event Action? RunRequested;
    public IReadOnlyList<string> Suggestions => choices;
    public int Line => Buffer.Snapshot.LineAt(Caret.Cursor);
    public IReadOnlyCollection<int> ExtraCarets => extra;
    public long Scroll => flow.Offset;
    public TextWrapping Wrapping { get; set; } = TextWrapping.Code;
    public CodeEditor(string id, string source = "") : this(id, new TextBuffer(source.ReplaceLineEndings("\n"))) { }
    public CodeEditor(string id, TextBuffer buffer) : base(id)
    {
        Buffer = buffer; Caret = new(buffer);
        flow = new(buffer.Snapshot.LineCount, Source, (line, cols) => Layout(line, cols).Height);
        buffer.Changed += Changed;
    }
    private int Source(int item) => projection == null ? item : projection[item];
    private int Index(int line)
    {
        if (projection == null) return line;
        int i = Array.BinarySearch(projection, line);
        return i >= 0 ? i : Math.Max(0, ~i - 1);
    }
    private void Changed(BufferChange change)
    {
        CancelJobs(); extra.Clear(); Message = null; follow = true;
        int first = change.Before.LineAt(change.Offset);
        if (change.Before.LineCount != change.After.LineCount || change.Before.LineAt(change.Offset + change.Removed) != first)
        { folded.Clear(); Project(); }
        else
        {
            rows.Remove(first);
            if (flow.Width > 0) flow.Invalidate(Index(first));
        }
        if (language != null) { Analysis = new([], []); analyze = true; analyzeAt = -1; }
        wake?.Invoke();
    }
    public void InvalidateStyles() { rows.Clear(); flow.Remeasure(); wake?.Invoke(); }
    public void ToggleFold(Fold fold)
    {
        if (fold.FirstLine < 0 || fold.LastLine <= fold.FirstLine || fold.LastLine >= Buffer.Snapshot.LineCount)
            throw new ArgumentOutOfRangeException(nameof(fold));
        if (!folded.Remove(fold.FirstLine)) folded.Add(fold.FirstLine, fold.LastLine);
        Project();
        if (Source(Index(Line)) != Line) Caret.MoveTo(Buffer.Snapshot.LineStart(Source(Index(Line))));
    }
    private void Project()
    {
        int previous = Source(flow.Capture().Index);
        int count = Buffer.Snapshot.LineCount;
        projection = null;
        if (folded.Count != 0)
        {
            var indices = new List<int>();
            for (int i = 0; i < count; i++) { indices.Add(i); if (folded.TryGetValue(i, out int end)) i = end; }
            projection = indices.ToArray();
        }
        rows.Clear(); flow.Reset(projection?.Length ?? count);
        flow.ScrollToItem(Index(Math.Clamp(previous, 0, count - 1)));
        follow = true;
    }
    private TextLayout Layout(int line, int cols)
    {
        if (rows.TryGet(line, out var cached)) return cached;
        var text = Buffer.Snapshot.GetLine(line);
        var pieces = highlight?.Invoke(line, text) ?? [new LayoutSpan(text, theme.Text)];
        var layout = new TextLayout(pieces, Math.Max(1, cols), Wrapping, tabSize: TabSize);
        if (layout.Text != text) throw new InvalidOperationException("Syntax spans must preserve source text.");
        rows.Put(line, layout, 256 + text.Length * 96L);
        return layout;
    }
    public void GoTo(int offset, bool extend = false)
    {
        if (extend) Caret.SelectTo(offset); else Caret.MoveTo(offset);
        if (Source(Index(Line)) != Line) { folded.Clear(); Project(); }
        follow = true; wake?.Invoke();
    }
    public void AddCaret(int offset)
    {
        int at = Buffer.Snapshot.Boundary(offset);
        if (at != Caret.Cursor) extra.Add(at);
    }
    public bool Find(string query, bool backwards = false, StringComparison comparison = StringComparison.OrdinalIgnoreCase)
    {
        if (query.Length == 0) return false;
        string text = Buffer.Text;
        int at = backwards ? text.AsSpan(0, Caret.SelectionStart).LastIndexOf(query, comparison) :
            text.IndexOf(query, Caret.SelectionStart + Caret.SelectionLength, comparison);
        if (at < 0) at = backwards ? text.LastIndexOf(query, comparison) : text.IndexOf(query, comparison);
        if (at < 0) return false;
        GoTo(at); Caret.SelectTo(Buffer.Snapshot.Boundary(at + query.Length, true)); return true;
    }
    public int ReplaceAll(string query, string value, StringComparison comparison = StringComparison.OrdinalIgnoreCase)
    {
        if (ReadOnly || query.Length == 0) return 0;
        var snapshot = Buffer.Snapshot;
        string source = Buffer.Text;
        var edits = new List<TextEdit>();
        value = value.ReplaceLineEndings("\n");
        for (int i = 0; (i = source.IndexOf(query, i, comparison)) >= 0; i += query.Length)
            if (i == snapshot.Boundary(i) && i + query.Length == snapshot.Boundary(i + query.Length)) edits.Add(new(i, query.Length, value));
        Buffer.Apply(edits.ToArray());
        return edits.Count;
    }
    private void MultiInsert(string value)
    {
        var edits = extra.Append(Caret.Cursor).Distinct().Order().Select(p => new TextEdit(p, 0, value)).ToArray();
        int primary = Array.FindIndex(edits, e => e.Offset == Caret.Cursor);
        Buffer.Apply(edits);
        for (int i = 0; i < edits.Length; i++)
        {
            int at = edits[i].Offset + value.Length * (i + 1);
            if (i == primary) Caret.MoveTo(at); else AddCaret(at);
        }
    }
    private void CancelJobs()
    {
        completionStop?.Cancel(); completionStop?.Dispose(); completionStop = null; completing = null;
        analysisStop?.Cancel(); analysisStop?.Dispose(); analysisStop = null; analyzing = null;
        choices = []; choice = 0;
    }
    private async Task Observe(Task task, CancellationToken token)
    {
        try { await task.ConfigureAwait(false); } catch (Exception) { /* shown on the owner thread */ }
        if (!token.IsCancellationRequested) wake?.Invoke();
    }
    public void Complete()
    {
        if (ReadOnly || language is not { } service) return;
        completionStop?.Cancel(); completionStop?.Dispose(); completionStop = new();
        completionOffset = Caret.Cursor;
        var offset = completionOffset; var snapshot = Buffer.Snapshot; var ct = completionStop.Token;
        completing = Task.Run(async () => await service.CompleteAsync(snapshot, offset, ct), ct);
        _ = Observe(completing, ct);
    }
    private void Refresh(Frame f)
    {
        if (analyze && language is { } service)
        {
            double now = f.Elapsed.TotalSeconds;
            if (analyzeAt < 0) analyzeAt = now + .09;
            if (now < analyzeAt) f.RedrawAfter(TimeSpan.FromSeconds(analyzeAt - now));
            else
            {
                analyze = false; analysisStop?.Dispose(); analysisStop = CancellationTokenSource.CreateLinkedTokenSource(f.SceneToken);
                var ct = analysisStop.Token; var snapshot = Buffer.Snapshot;
                analyzing = Task.Run(async () => await service.AnalyzeAsync(snapshot, ct), ct);
                _ = Observe(analyzing, ct);
            }
        }
        if (analyzing is { IsCompleted: true } a)
        {
            if (a.IsCompletedSuccessfully) Analysis = a.Result;
            else if (a.Exception != null) Message = a.Exception.GetBaseException().Message;
            analyzing = null;
        }
        if (completing is { IsCompleted: true } c)
        {
            if (c.IsCompletedSuccessfully && Caret.Cursor == completionOffset) { choices = c.Result; choice = 0; }
            else if (c.Exception != null) Message = c.Exception.GetBaseException().Message;
            completing = null;
        }
    }
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (find != null)
        {
            if (input is KeyInput { Key: ConsoleKey.Escape }) find = replacement = null;
            else if (input is KeyInput { Key: ConsoleKey.Enter })
            {
                if (replacement != null) Message = $"{ReplaceAll(find.Text, replacement.Text)} replaced";
                else if (!Find(find.Text)) Message = "No match";
                find = replacement = null;
            }
            else if (input is KeyInput { Key: ConsoleKey.R, Control: true } && !ReadOnly) replacement = new();
            else if (input is PasteInput paste) (replacement ?? find).Insert(paste.Text, context.Seconds);
            else if (input is KeyInput k) (replacement ?? find).Handle(k, context.Seconds);
            return true;
        }
        if (input is MouseInput mouse)
        {
            if (mouse.WheelDelta != 0) { flow.Scroll(mouse); follow = false; return true; }
            if (mouse.Kind == MouseKind.Release) { dragging = false; return true; }
            if (Click(input)) dragging = true;
            else if (mouse.Kind != MouseKind.Move || !dragging) return false;
            foreach (var item in visible)
            {
                if (mouse.Y < item.Area.Y || mouse.Y >= item.Area.Bottom) continue;
                int at = Buffer.Snapshot.LineStart(item.Line) + item.Layout.InsertionAt(mouse.X - item.Area.X, mouse.Y - item.Area.Y);
                if (mouse.Modifiers.HasFlag(ConsoleModifiers.Alt)) AddCaret(at);
                else if (context.ClickCount >= 2)
                {
                    var snap = Buffer.Snapshot;
                    int start = snap.LineStart(item.Line), end = snap.LineEnd(item.Line);
                    if (context.ClickCount == 2)
                    {
                        int a = at, b = at;
                        while (a > start && !char.IsWhiteSpace(snap[a - 1])) a--;
                        while (b < end && !char.IsWhiteSpace(snap[b])) b++;
                        start = a; end = b;
                    }
                    GoTo(start); Caret.SelectTo(end); dragging = false;
                }
                else { extra.Clear(); GoTo(at, mouse.Kind == MouseKind.Move || mouse.Modifiers.HasFlag(ConsoleModifiers.Shift)); }
                return true;
            }
            return false;
        }
        if (input is KeyInput { Kind: KeyEventKind.Release }) return false;
        if (input is KeyInput { Control: true, Key: ConsoleKey.C or ConsoleKey.X } copy && HandlesCopy)
        {
            CopyRequested?.Invoke(Buffer.Snapshot.GetText(Caret.SelectionStart, Caret.SelectionLength));
            if (!ReadOnly && copy.Key == ConsoleKey.X) Buffer.Delete(Caret.SelectionStart, Caret.SelectionLength);
            return true;
        }
        if (input is KeyInput { Key: ConsoleKey.Enter, Control: true } or KeyInput { Key: ConsoleKey.F9 } && RunRequested != null) { RunRequested(); return true; }
        if (input is KeyInput { Key: ConsoleKey.F, Control: true }) { find = new(); return true; }
        if (input is KeyInput { Key: ConsoleKey.F8 })
        {
            if (folded.TryGetValue(Line, out var end)) ToggleFold(new(Line, end));
            else if (Analysis.Folds.FirstOrDefault(fold => fold.FirstLine == Line) is { LastLine: > 0 } fold) ToggleFold(fold);
            return true;
        }
        if (input is KeyInput k2 && choices.Count > 0)
        {
            if (k2.Key == ConsoleKey.Escape) { choices = []; return true; }
            if (k2.Key is ConsoleKey.DownArrow or ConsoleKey.UpArrow) { choice = (choice + (k2.Key == ConsoleKey.UpArrow ? -1 : 1) + choices.Count) % choices.Count; return true; }
            if (!ReadOnly && k2.Key is ConsoleKey.Enter or ConsoleKey.RightArrow or ConsoleKey.Tab) return Caret.Insert(choices[choice]);
            choices = [];
        }
        follow = true;
        if (input is KeyInput { Key: ConsoleKey.UpArrow or ConsoleKey.DownArrow or ConsoleKey.PageUp or ConsoleKey.PageDown } vertical)
        {
            int dy = vertical.Key is ConsoleKey.UpArrow or ConsoleKey.PageUp ? -1 : 1;
            if (vertical.Key is ConsoleKey.PageUp or ConsoleKey.PageDown) dy *= Math.Max(1, flow.Height - 2);
            var snap = Buffer.Snapshot;
            int item = Index(Line), line = Source(item);
            var layout = Layout(line, width);
            var rect = layout.CaretBounds(Math.Min(layout.Text.Length, Caret.Cursor - snap.LineStart(line)));
            preferred ??= rect.X;
            int y = rect.Y + dy;
            while (y < 0 && item > 0) { line = Source(--item); layout = Layout(line, width); y += layout.Height; }
            while (y >= layout.Height && item + 1 < flow.Count) { y -= layout.Height; line = Source(++item); layout = Layout(line, width); }
            GoTo(snap.LineStart(line) + layout.InsertionAt(preferred.Value, y), vertical.Shift); return true;
        }
        preferred = null;
        if (input is KeyInput { Key: ConsoleKey.Escape } && extra.Count > 0) { extra.Clear(); return true; }
        if (ReadOnly && input is not KeyInput { Key: ConsoleKey.Home or ConsoleKey.End or ConsoleKey.LeftArrow or ConsoleKey.RightArrow } &&
            input is not KeyInput { Control: true, Key: ConsoleKey.A }) return false;
        if (input is KeyInput { Key: ConsoleKey.Spacebar, Control: true }) { Complete(); return true; }
        if (input is KeyInput { Key: ConsoleKey.Tab } && !ReadOnly) return Caret.Insert("\t");
        if (extra.Count > 0 && Caret.SelectionLength == 0)
        {
            if (input is PasteInput multi) { MultiInsert(multi.Text.ReplaceLineEndings("\n")); return true; }
            if (input is KeyInput { IsText: true } letter && !char.IsSurrogate(letter.Char)) { MultiInsert(letter.AssociatedText ?? letter.Char.ToString()); return true; }
        }
        bool handled = input switch { PasteInput p => Caret.Insert(p.Text), KeyInput key => Caret.Handle(key), _ => false };
        if (handled && Source(Index(Line)) != Line) { folded.Clear(); Project(); }
        return handled;
    }
    public override void Draw(Frame f, Rect area)
    {
        if (area.Width < 9 || area.Height < 2) return;
        var state = Register(f, area); f.Input.Describe(Id, "TextBox", Id);
        wake = f.Wake; Refresh(f);
        var c = f.Canvas; var t = Palette ?? f.Theme; var snap = Buffer.Snapshot;
        gutter = Math.Max(4, snap.LineCount.ToString().Length + 2);
        int cols = Math.Max(1, area.Width - gutter - (Minimap ? 3 : 1));
        if (theme != t || width != cols || Wrapping != wrapping)
        { theme = t; width = cols; wrapping = Wrapping; rows.Clear(); flow.Remeasure(); follow = true; }
        var content = area with { Height = area.Height - 1 };
        int active = Index(Line);
        if (follow && (flow.StartOf(active) < flow.Offset || flow.StartOf(active) >= flow.Offset + content.Height))
            flow.ScrollToItem(active, content.Height / 3);
        visible.Clear(); c.Fill(area, t.Background); c.PushClip(content);
        try
        {
            var items = flow.Measure(cols, content.Height);
            if (follow)
            {
                int line = Source(active);
                var layout = Layout(line, cols);
                int pos = Caret.Cursor - snap.LineStart(line);
                var caret = layout.CaretBounds(Math.Clamp(pos, 0, layout.Text.Length));
                long y = flow.StartOf(active) + caret.Y;
                if (y < flow.Offset || y >= flow.Offset + content.Height)
                { flow.ScrollTo(y - content.Height / 2); items = flow.Measure(cols, content.Height); }
                follow = false;
            }
            foreach (var row in items) DrawLine(f, content, row, state.Focused);
            if (Minimap)
                for (int y = 0; y < content.Height; y++)
                {
                    long at = y * flow.TotalHeight / content.Height;
                    int line = Source(flow.IndexAt(at));
                    int len = snap.LineEnd(line) - snap.LineStart(line);
                    c.Set(area.Right - 1, area.Y + y, len == 0 ? ' ' : len > 60 ? '█' : len > 20 ? '▓' : '░', at >= flow.Offset && at < flow.Offset + content.Height ? t.Primary : t.Muted);
                }
        }
        finally { c.PopClip(); }
        string status = find != null ? $"Find: {find.Text}  " + (replacement != null ? $"Replace: {replacement.Text}" : "Ctrl+R replace  Enter find") :
            choices.Count > 0 ? $" {choice + 1}/{choices.Count}  {choices[choice]}   Enter accept  Esc close" :
            Message ?? $" {(ReadOnly ? "VIEW" : "EDIT")}  {Line + 1}:{Caret.Cursor - snap.LineStart(Line) + 1}   Ctrl+F find" +
                (Language != null && !ReadOnly ? "   Ctrl+Space suggest" : "") + (Analysis.Folds.Count > 0 ? "   F8 fold" : "");
        c.Fill(area.Row(area.Height - 1), t.Surface); f.Text(area.Row(area.Height - 1), status, t.Primary);
    }
    private void DrawLine(Frame f, Rect area, FlowItem row, bool focused)
    {
        int line = Source(row.Index), y = area.Y + row.Y;
        var layout = Layout(line, width); var c = f.Canvas; var t = theme;
        var bounds = new Rect(area.X + gutter, y, width, row.Height);
        visible.Add((line, bounds, layout));
        var snap = Buffer.Snapshot;
        int start = snap.LineStart(line), end = snap.LineEnd(line);
        if (LineBackground?.Invoke(line) is { } paper) c.Fill(bounds, paper);
        c.Text(area.X, y, (line + 1).ToString().PadLeft(gutter - 2) + (folded.ContainsKey(line) ? "+" : " "), line == Line ? t.Primary : t.Muted);
        var marks = new List<TextMark>();
        foreach (var d in Analysis.Diagnostics)
            if (d.Offset >= start && d.Offset <= end)
            {
                var color = d.Level == DiagnosticLevel.Error ? t.Danger : t.Warning;
                c.Set(bounds.X - 1, y, '!', color);
                marks.Add(new(d.Offset - start, d.Length, t.Surface, color));
            }
        if (Caret.SelectionLength > 0) marks.Add(new(Caret.SelectionStart - start, Caret.SelectionLength, t.Primary, t.Background));
        layout.Draw(c, bounds, marks: System.Runtime.InteropServices.CollectionsMarshal.AsSpan(marks));
        if (IndentGuides && TabSize > 0)
            for (int i = TabSize; i < Math.Min(width, layout.Text.Length - layout.Text.AsSpan().TrimStart(' ').Length); i += TabSize)
                c.Set(bounds.X + i - 1, y, c.Ascii ? '|' : '│', t.Muted);
        if (!focused) return;
        void DrawCaret(int at, bool primary)
        {
            if (at < start || at > end) return;
            var r = layout.CaretBounds(at - start);
            for (int i = 0; i < r.Width; i++)
            {
                int col = bounds.X + r.X + i, rowY = y + r.Y;
                if (c.Visible(col, rowY)) c.Row(rowY)[col] = c[col, rowY] with { Foreground = t.Background, Background = t.Primary };
            }
            if (primary && choices.Count > 0 && at == end) c.Text(bounds.X + r.X + 1, y + r.Y, choices[choice], t.Muted, CellStyle.Dim, Math.Max(0, width - r.X - 1));
        }
        DrawCaret(Caret.Cursor, true);
        foreach (int at in extra) DrawCaret(at, false);
    }
    public void Dispose() { CancelJobs(); Caret.Dispose(); Buffer.Changed -= Changed; rows.Clear(); wake = null; }
}
