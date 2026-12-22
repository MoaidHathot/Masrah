using Markdig.Renderers.Html;
using Markdig.Syntax;
using Masrah.Globalization;

namespace Masrah.Markdown;

/// <summary>Host-provided component. No code, process, network or file access is inferred
/// from a fence. Use the ordinal when naming controls in repeated components.</summary>
public readonly record struct ComponentContext(int Index, int SourceLine, string Body);
public sealed class ComponentRegistry
{
    private readonly Dictionary<string, Func<ComponentContext, IWidget>> factories = new(StringComparer.Ordinal);
    public ComponentRegistry Register(string language, Func<ComponentContext, IWidget> factory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(language); ArgumentNullException.ThrowIfNull(factory);
        factories.Add(language, factory); return this;
    }
    internal IWidget? Bind(int i, Block block) => block is FencedCodeBlock { Info: { } key } fence && factories.TryGetValue(key, out var factory)
        ? factory(new(i, block.Line + 1, fence.Lines.ToString())) : null;
}

/// <summary>View a parsed document with estimated, variable-height blocks. Layout is lazy;
/// navigation and source searches do not require measuring preceding paragraphs.</summary>
public sealed class VirtualDocument : Control, IDisposable
{
    private readonly MarkdownDocument document;
    private readonly ResourceCache<int, MarkdownPage> pages;
    private readonly Dictionary<int, IWidget> widgets = [];
    private readonly List<(Rect Area, string? Link, MarkdownImage? Picture)> targets = [];
    private readonly ComponentRegistry? components;
    private MarkdownOptions? measured;
    private int lastWidth;
    private readonly string timingId;
    private long lastOffset;
    private WheelAccumulator wheel;
    public VirtualFlow<int> Flow { get; }
    public CacheStats Cache => pages.Stats;
    public MarkdownOptions Options { get; set; } = new();
    public Func<MarkdownImage, RgbImage?>? ResolveImage { get; set; }
    public event Action<string>? LinkClicked;
    public event Action<MarkdownImage>? ImageClicked;
    public override int Height => 25;
    public override int Width => 90;
    public int SourceLine => Flow.Count == 0 ? 1 : document.Tree[Flow.IndexAt(Flow.Offset)].Line + 1;
    public VirtualDocument(string id, MarkdownDocument source, ComponentRegistry? components = null, ResourceBudget? budget = null) : base(id)
    {
        document = source; this.components = components; timingId = id + "/layout";
        pages = new(budget ?? new ResourceBudget(8 * 1024 * 1024));
        Flow = new(source.Tree.Count, static i => i, Measure, 2);
    }
    private MarkdownPage Page(int index, int columns)
    {
        if (pages.TryGet(index, out var page)) return page;
        page = new MarkdownPage(document, columns, measured ?? Options, index);
        long bytes = 256;
        foreach (var row in page.Rows) bytes += 128 + 64L * (row.Runs.Count + row.Media.Count) + row.Used * 2L;
        pages.Put(index, page, bytes);
        return page;
    }
    private int Measure(int i, int columns)
    {
        if (components != null && !widgets.ContainsKey(i) && components.Bind(i, document.Tree[i]) is { } widget) widgets.Add(i, widget);
        return Math.Max(1, (widgets.TryGetValue(i, out var view) ? view.Height : Page(i, columns).Rows.Count) + (i == Flow.Count - 1 ? 0 : 1));
    }
    public void Invalidate(int block) { pages.Remove(block); if (Flow.Width > 0) Flow.Invalidate(block); }
    public void GoToSourceLine(int line)
    {
        if (Flow.Count == 0) return;
        int lo = 0, hi = Flow.Count;
        while (lo + 1 < hi) { int mid = (lo + hi) / 2; if (document.Tree[mid].Line < line) lo = mid; else hi = mid; }
        Flow.ScrollToItem(lo);
    }
    public bool JumpTo(string anchor)
    {
        var key = anchor.TrimStart('#');
        for (int i = 0; i < Flow.Count; i++)
            if (document.Tree[i] is HeadingBlock h && string.Equals(h.GetAttributes().Id, key, StringComparison.OrdinalIgnoreCase))
            { Flow.ScrollToItem(i); return true; }
        return false;
    }
    public int FindSource(string text, int start = 0)
    {
        if (text.Length == 0) return -1;
        int found = document.Source.IndexOf(text, start, StringComparison.OrdinalIgnoreCase);
        if (found >= 0) GoToSourceLine(1 + document.Source.AsSpan(0, found).Count('\n'));
        return found;
    }
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (input is MouseInput m)
        {
            if (m.WheelDelta != 0) { Flow.ScrollBy(wheel.Consume(-m.WheelDelta)); return true; }
            if (!Click(input)) return false;
            foreach (var hit in targets)
            {
                if (!hit.Area.Contains(m.X, m.Y)) continue;
                if (hit.Link is { } link) { if (!link.StartsWith('#') || !JumpTo(link)) LinkClicked?.Invoke(link); }
                else if (hit.Picture != null) ImageClicked?.Invoke(hit.Picture);
                return true;
            }
        }
        if (input is not KeyInput { Kind: not KeyEventKind.Release } key) return false;
        switch (key.Key)
        {
            case ConsoleKey.Home: Flow.ScrollTo(0); break;
            case ConsoleKey.End: if (Flow.Count > 0) Flow.ScrollToItem(Flow.Count - 1); break;
            case ConsoleKey.PageUp: Flow.ScrollBy(-Math.Max(1, Flow.Height - 1)); break;
            case ConsoleKey.PageDown: Flow.ScrollBy(Math.Max(1, Flow.Height - 1)); break;
            case ConsoleKey.UpArrow: Flow.ScrollBy(-1); break;
            case ConsoleKey.DownArrow: Flow.ScrollBy(1); break;
            default: return false;
        }
        return true;
    }
    public override void Draw(Frame f, Rect area)
    {
        if (area.IsEmpty) return;
        Register(f, area); f.Input.Describe(Id, "Document", Id);
        var canvas = f.Canvas;
        var options = Options with { Ascii = canvas.Ascii, ScaledTitles = false,
            CellAspect = canvas.NativeImages ? f.Geometry.Aspect : 2,
            MaximumImageRows = Options.MaximumImageRows > 0 ? Options.MaximumImageRows : MarkdownOptions.AutomaticImageRows(area.Height) };
        int width = options.ReadingWidth > 0 ? Math.Min(area.Width, options.ReadingWidth) : area.Width;
        if (width != lastWidth || measured != options)
        {
            pages.Clear(); lastWidth = width; measured = options;
            Flow.Remeasure();
        }
        targets.Clear(); canvas.Fill(area, options.Theme.Background);
        var content = new Rect(area.X + (area.Width - width) / 2, area.Y, width, area.Height);
        using (f.Diagnostics.Measure(timingId)) Flow.Measure(width, area.Height);
        if (Math.Abs(Flow.Offset - lastOffset) < area.Height) canvas.HintScroll(area, (int)(Flow.Offset - lastOffset));
        lastOffset = Flow.Offset;
        Flow.DrawMeasured(f, content, DrawBlock);
    }
    private void DrawBlock(Frame f, Rect bounds, int i)
    {
        if (widgets.TryGetValue(i, out var widget)) { f.Widget(widget, bounds with { Height = widget.Height }); return; }
        var page = Page(i, bounds.Width);
        var canvas = f.Canvas;
        var t = measured!.Theme;
        int start = Math.Max(0, canvas.Clip.Y - bounds.Y);
        for (int n = start; n < page.Rows.Count && bounds.Y + n < canvas.Clip.Bottom; n++)
        {
            var row = page.Rows[n];
            int x = bounds.X + row.Offset, y = bounds.Y + n;
            if (row.Background is { } bg) canvas.Fill(x, y, row.Width, 1, bg);
            if (row.HeadingLevel != 0) f.Semantics?.Add($"{Id}/title/{i}/{n}", Role.Text, row.Text, bounds.Row(n), parentId: Id);
            if (Bidi.NeedsLayout(row.Text))
            {
                var layout = new TextLayout(row.Runs.Select(r => new LayoutSpan(r.Text, r.Ink, r.Style, r.Background, r.Link)), row.Width, TextWrapping.None);
                layout.Draw(canvas, new(x, y, row.Width, 1));
                for (int col = 0; col < row.Width; col++)
                    if (layout.HitTest(col, 0)?.Link is { } link) targets.Add((new(x + col, y, 1, 1), link, null));
            }
            else foreach (var run in row.Runs)
            {
                string? url = run.Link != null && Uri.TryCreate(run.Link, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" or "mailto" ? uri.AbsoluteUri : null;
                int w = canvas.Text(x, y, run.Text, run.Ink, run.Style, bounds.Right - x, run.Background, url);
                if (run.Link != null) targets.Add((new(x, y, w, 1), run.Link, null));
                x += w;
            }
            foreach (var media in row.Media)
            {
                var r = media.Area;
                if (n != start && r.Y != 0) continue;
                var slot = r with { X = bounds.X + row.Offset + r.X, Y = y + r.Y };
                targets.Add((slot.Intersect(canvas.Clip), media.Image.Link, media.Image));
                f.Semantics?.Add($"{Id}/image/{i}/{n + r.Y}/{r.X}", Role.Image, media.Image.Alt, slot, parentId: Id);
                if (!canvas.Ascii && ResolveImage?.Invoke(media.Image) is { } image)
                    DocumentImage.Draw(canvas, slot, image, f.CellSize ?? new(10, 20), f.NativeProtocol, t.Background);
                else f.Text(slot.Row(slot.Height / 2), media.Image.Alt, t.Muted);
            }
        }
    }
    public void Dispose()
    {
        pages.Clear();
        foreach (var widget in widgets.Values.OfType<IDisposable>().Distinct()) widget.Dispose();
        widgets.Clear();
    }
}
