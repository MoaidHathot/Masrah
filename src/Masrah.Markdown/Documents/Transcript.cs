using System.Text;
using Masrah.Globalization;
using Masrah.Markdown;

namespace Masrah.Documents;

public sealed record Attachment(string Label, RgbImage? Thumbnail = null, object? Value = null);

/// <summary>Shared variable-height surface for chat messages, notebook cells and tool output.
/// Append and update on the UI loop. Only visible cells are measured and painted.</summary>
public class Transcript : Control
{
    private sealed class Item(string label, string text, IWidget? widget, int height, Attachment? attachment)
    {
        public string Label = label;
        public readonly StringBuilder Text = new(text);
        public IWidget? Widget = widget;
        public int Height = height;
        public Attachment? File = attachment;
    }
    private readonly List<Item> items = [];
    private readonly List<(Rect Bounds, Attachment File)> hits = [];
    private readonly HashSet<int> dirty = [];
    private readonly ResourceCache<int, MarkdownPage> pages = new(new(8 << 20));
    private int width;
    private Theme? previous;
    private Action? wake;
    private long lastOffset;
    public int Count => items.Count;
    public VirtualFlow<int> Flow { get; }
    public event Action<Attachment>? AttachmentClicked;
    public override int Width => 90;
    public override int Height => 24;
    public Transcript(string id) : base(id) => Flow = new(0, static i => i, Measure, 4);
    protected int Add(string label, string text, IWidget? widget = null, int height = 0, Attachment? attachment = null)
    {
        items.Add(new(label, text, widget, height, attachment));
        Flow.Append(); wake?.Invoke(); return items.Count - 1;
    }
    protected void Update(int index, string? label = null, string? text = null, IWidget? widget = null, int height = 0, bool append = false)
    {
        var item = items[index];
        if (label != null) item.Label = label;
        if (text != null)
        {
            if (!append) item.Text.Clear();
            item.Text.Append(text); pages.Remove(index);
        }
        item.Widget = widget; item.Height = height;
        if (dirty.Add(index)) wake?.Invoke();
    }
    private MarkdownPage Page(int i, int columns)
    {
        if (pages.TryGet(i, out var page)) return page;
        page = new MarkdownDocument(items[i].Text.ToString()).Layout(columns, new MarkdownOptions { Theme = previous ?? MarkdownThemes.GitHubDark, Ascii = true });
        pages.Put(i, page, 512 + items[i].Text.Length * 4L + page.Rows.Count * 256L);
        return page;
    }
    private int Measure(int i, int w)
    {
        var item = items[i];
        return 2 + (item.Widget != null ? (item.Height > 0 ? item.Height : item.Widget.Height) : 0) +
            (item.Text.Length == 0 ? 0 : Page(i, w).Rows.Count) + (item.File == null ? 0 : item.File.Thumbnail == null ? 1 : 7);
    }
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (input is MouseInput m)
        {
            if (m.WheelDelta != 0) { Flow.Scroll(m); return true; }
            if (Click(m)) foreach (var hit in hits)
                if (hit.Bounds.Contains(m.X, m.Y)) { AttachmentClicked?.Invoke(hit.File); return true; }
        }
        if (input is not KeyInput { Kind: not KeyEventKind.Release } k) return false;
        switch (k.Key)
        {
            case ConsoleKey.Home: Flow.ScrollTo(0); break;
            case ConsoleKey.End: Flow.ScrollTo(Flow.Maximum); break;
            case ConsoleKey.UpArrow: Flow.ScrollBy(-1); break;
            case ConsoleKey.DownArrow: Flow.ScrollBy(1); break;
            case ConsoleKey.PageUp: Flow.ScrollBy(1 - Flow.Height); break;
            case ConsoleKey.PageDown: Flow.ScrollBy(Flow.Height - 1); break;
            default: return false;
        }
        return true;
    }
    public override void Draw(Frame frame, Rect area)
    {
        if (area.IsEmpty) return;
        Register(frame, area); frame.Input.Describe(Id, "Document", Id);
        wake = frame.Wake;
        var t = Palette ?? frame.Theme;
        hits.Clear();
        if (previous != t || width != area.Width)
        {
            pages.Clear(); previous = t; width = area.Width;
            bool bottom = Flow.PinEnd && Flow.Maximum == Flow.Offset;
            Flow.Remeasure();
            if (bottom) Flow.ScrollTo(Flow.Maximum);
        }
        else foreach (var i in dirty) Flow.Invalidate(i);
        dirty.Clear();
        frame.Canvas.Fill(area, t.Background);
        Flow.Draw(frame, area, PaintCell);
        if (Math.Abs(Flow.Offset - lastOffset) < area.Height) frame.Canvas.HintScroll(area, (int)(Flow.Offset - lastOffset));
        lastOffset = Flow.Offset;
    }
    private void PaintCell(Frame f, Rect r, int i)
    {
        var item = items[i]; var c = f.Canvas; var t = previous!;
        c.Fill(r.Row(0), t.Surface);
        f.Text(r, " " + item.Label, t.Primary, CellStyle.Bold);
        f.Semantics?.Add($"{Id}/{i}", Role.Group, item.Label, r, parentId: Id);
        int y = r.Y + 1;
        if (item.Widget is { } widget)
        {
            var box = new Rect(r.X, y, r.Width, item.Height > 0 ? item.Height : widget.Height);
            if (!box.Intersect(c.Clip).IsEmpty) f.Widget(widget, box);
            y += box.Height;
        }
        if (item.Text.Length > 0)
        {
            var page = Page(i, r.Width);
            for (int n = Math.Max(0, c.Clip.Y - y); n < page.Rows.Count && y + n < c.Clip.Bottom; n++)
            {
                var line = page.Rows[n]; int x = r.X + line.Offset;
                if (line.Background is { } paper) c.Fill(x, y + n, line.Width, 1, paper);
                if (Bidi.NeedsLayout(line.Text))
                    new TextLayout(line.Runs.Select(run => new LayoutSpan(run.Text, run.Ink, run.Style, run.Background)), Math.Max(1, line.Width), TextWrapping.None)
                        .Draw(c, new(x, y + n, line.Width, 1));
                else foreach (var run in line.Runs)
                    x += c.Text(x, y + n, run.Text, run.Ink, run.Style, r.Right - x, run.Background);
                foreach (var media in line.Media) f.Text(new(r.X + media.Area.X, y + n, media.Area.Width, 1), media.Image.Alt, t.Muted);
            }
            y += page.Rows.Count;
        }
        if (item.File is { } file)
        {
            var slot = new Rect(r.X, y, r.Width, file.Thumbnail == null ? 1 : 7);
            hits.Add((slot.Intersect(c.Clip), file));
            f.Text(slot, file.Label, t.Secondary, CellStyle.Underline);
            if (file.Thumbnail != null) DocumentImage.Draw(c, slot.Below(1), file.Thumbnail, f.CellSize ?? new(10, 20), f.NativeProtocol, t.Background);
        }
    }
}

public enum Speaker { User, Assistant, Tool, System }

/// <summary>Multiple deltas received before the next paint incur only one new Markdown layout.</summary>
public sealed class ChatView : Transcript
{
    public ChatView(string id) : base(id) => Flow.PinEnd = true;
    public int Append(Speaker speaker, string markdown, Attachment? attachment = null, string? label = null) =>
        Add(label ?? speaker.ToString(), markdown, attachment: attachment);
    public void AppendText(int index, string delta) => Update(index, text: delta, append: true);
    public int ToolResult(string name, string markdown, IWidget? result = null) => Add($"Tool · {name}", markdown, result);
}

public sealed record CellResult(string Markdown, IWidget? Output = null);

/// <summary>Only cells created by the host with an explicit callback can execute. Markdown
/// fences are never executable. Edits invalidate results and cancel outstanding work.</summary>
public sealed class Notebook(string id) : Transcript(id), IDisposable
{
    private sealed class Code(string name, CodeEditor editor, int output, Func<string, CancellationToken, Task<CellResult>> evaluate)
    {
        public string Name => name;
        public CodeEditor Editor => editor;
        public int Output => output;
        public Func<string, CancellationToken, Task<CellResult>> Evaluate => evaluate;
        public CancellationTokenSource? Stop;
        public Task<CellResult>? Job;
    }
    private readonly Dictionary<int, Code> cells = [];
    private CancellationToken scene;
    private Action? requestDraw;
    public int Markdown(string title, string content) => Add(title, content);
    public int Widget(string title, IWidget widget) => Add(title, "", widget);
    public int CodeCell(string title, string text, Func<string, CancellationToken, Task<CellResult>> evaluate, int rows = 6)
    {
        var editor = new CodeEditor($"{Id}/input/{Count}", text);
        int index = Add($"{title}   Ctrl+Enter / F9 run", "", editor, Math.Max(3, rows));
        var cell = new Code(title, editor, Add("Output · not run", ""), evaluate);
        cells.Add(index, cell);
        editor.RunRequested += () => Run(index);
        editor.Buffer.Changed += _ => { Cancel(index); Update(cell.Output, "Output · edited", ""); };
        return index;
    }
    public CodeEditor Editor(int index) => cells[index].Editor;
    public void Cancel(int index)
    {
        var cell = cells[index];
        cell.Stop?.Cancel(); cell.Stop?.Dispose(); cell.Stop = null; cell.Job = null;
        Update(cell.Output, "Output · cancelled", "");
    }
    public Task<CellResult> Run(int index)
    {
        Cancel(index);
        var cell = cells[index];
        var source = cell.Editor.Buffer.Text;
        cell.Stop = CancellationTokenSource.CreateLinkedTokenSource(scene);
        var token = cell.Stop.Token;
        cell.Job = Task.Run(() => cell.Evaluate(source, token), token);
        Update(cell.Output, "Output · running", "");
        _ = WakeWhenDone(cell.Job, token);
        return cell.Job;
    }
    private async Task WakeWhenDone(Task<CellResult> job, CancellationToken token)
    {
        try { await job.ConfigureAwait(false); } catch (Exception) { /* shown in Draw */ }
        if (!token.IsCancellationRequested) requestDraw?.Invoke();
    }
    public override void Draw(Frame f, Rect area)
    {
        scene = f.SceneToken; requestDraw = f.Wake;
        foreach (var cell in cells.Values)
        {
            if (cell.Job is not { IsCompleted: true } job) continue;
            if (job.IsCompletedSuccessfully && !cell.Stop!.IsCancellationRequested) Update(cell.Output, "Output", job.Result.Markdown, job.Result.Output);
            else Update(cell.Output, "Output · stopped", job.Exception?.GetBaseException().Message ?? "Cancelled");
            cell.Stop?.Dispose(); cell.Stop = null; cell.Job = null;
        }
        base.Draw(f, area);
    }
    public void Dispose()
    {
        requestDraw = null;
        foreach (var cell in cells.Values) { cell.Stop?.Cancel(); cell.Stop?.Dispose(); cell.Editor.Dispose(); }
    }
}
