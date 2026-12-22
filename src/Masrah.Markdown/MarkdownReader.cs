using System.Globalization;
using System.Text;
using Masrah.Globalization;

namespace Masrah.Markdown;

/// <summary>Keep one per document view. Hosts supply decoded media and own clipboard and
/// link handling. Only visible image placements call ResolveImage.</summary>
public sealed class MarkdownReader(string id, MarkdownDocument document) : Control(id)
{
    public MarkdownReader(string id, string source) : this(id, new MarkdownDocument(source)) { }

    private readonly List<(Rect Area, string? Target, string? Code, MarkdownImage? Image)> hits = [];
    private readonly Dictionary<int, VisualLine> visual = [];
    private MarkdownDocument? previous;
    private MarkdownOptions? measured;
    private int height, index = -1;
    private int[]? starts;
    private string? logical;
    private readonly List<int> matches = [];
    private int anchor = -1, cursor = -1;
    private bool dragging;
    private Rect viewport;
    private string query = "";
    private WheelAccumulator wheel;
    public int WheelLines { get; set; } = 3;
    private (MarkdownImage Image, int Occurrence, int ScreenRow, double Fraction)? zoomAnchor;
    public double Zoom { get; private set; } = 1;
    public void ZoomTo(double scale, int? pointerX = null, int? pointerY = null)
    {
        if (!double.IsFinite(scale)) throw new ArgumentOutOfRangeException(nameof(scale));
        Zoom = Math.Clamp(scale, .25, 8);
        if (Page == null || Page.Rows.Count == 0) return;
        int y = Math.Clamp((pointerY ?? viewport.Y) - viewport.Y, 0, Math.Max(0, height - 1));
        int index = Offset + y;
        if ((uint)index >= LineCount) return;
        var row = Page.Rows[index];
        foreach (var p in row.Media)
        {
            int x = (pointerX ?? viewport.X + row.Offset + p.Area.X) - viewport.X - row.Offset;
            if (x < p.Area.X || x >= p.Area.Right) continue;
            int occurrence = 0;
            for (int i = 0; i <= index + p.Area.Y; i++)
                foreach (var slot in Page.Rows[i].Media)
                    if (slot.Image == p.Image && slot.Area.Y == 0 && (i < index + p.Area.Y || slot.Area.X < p.Area.X)) occurrence++;
            zoomAnchor = (p.Image, occurrence, y, (.5 - p.Area.Y) / p.Area.Height);
            return;
        }
    }

    public MarkdownDocument Document { get; set; } = document;
    public string Source { get => Document.Source; set { if (value != Source) Document = new(value); } }
    public MarkdownOptions Options { get; set; } = new();
    public MarkdownPage? Page { get; private set; }
    public int Offset { get; private set; }
    public int LineCount => Page?.Rows.Count ?? 0;
    public int SourceLine => LineCount == 0 ? 1 : Math.Max(1, Page!.Rows[Offset].SourceLine);
    public string? HoveredLink { get; private set; }
    public string Query => query;
    public int MatchCount => matches.Count;
    public int MatchNumber => index + 1;
    public string Selection => anchor >= 0 && cursor >= 0 ? logical![Math.Min(anchor, cursor)..Math.Max(anchor, cursor)] : "";
    public bool Bidirectional { get; set; }
    public Func<MarkdownImage, RgbImage?>? ResolveImage { get; set; }
    public event Action<MarkdownImage>? ImageClicked;
    public event Action<string>? LinkClicked;
    public event Action<string>? CopyRequested;
    public override int Width => 84;
    public override int Height => 22;
    public override bool CapturesPointer => true;
    public override bool HandlesCopy => anchor >= 0 && anchor != cursor && CopyRequested != null;

    public void ScrollTo(int row) => Offset = Math.Clamp(row, 0, Math.Max(0, LineCount - height));
    public bool JumpTo(string target)
    {
        int row = Page?.FindAnchor(target) ?? -1;
        if (row < 0) return false;
        ScrollTo(row);
        return true;
    }
    public void GoToSourceLine(int line)
    {
        if (Page == null) return;
        int best = 0, distance = int.MaxValue;
        for (int i = 0; i < LineCount; i++)
        {
            int d = Math.Abs(Page.Rows[i].SourceLine - Math.Max(1, line));
            if (Page.Rows[i].JoinedSource is { } joined) d = Math.Min(d, Math.Abs(joined.Line - Math.Max(1, line)));
            if (d >= distance || Page.Rows[i].Width == 0) continue;
            best = i; distance = d;
            if (d == 0) break;
        }
        ScrollTo(best);
    }
    public void Find(string text)
    {
        query = text;
        Match(true);
    }

    private void IndexText()
    {
        if (logical != null || Page == null) return;
        var b = new StringBuilder();
        starts = new int[LineCount];
        for (int i = 0; i < LineCount; i++)
        {
            var row = Page.Rows[i];
            if (i > 0) b.Append(row.Join ?? "\n");
            starts[i] = b.Length;
            b.Append(row.Text.AsSpan(row.Prefix));
        }
        logical = b.ToString();
    }

    private void Match(bool jump)
    {
        matches.Clear();
        index = -1;
        if (query.Length == 0 || Page == null) return;
        IndexText();
        for (int at = 0; (at = logical!.IndexOf(query, at, StringComparison.OrdinalIgnoreCase)) >= 0; at += query.Length)
            matches.Add(at);
        if (matches.Count == 0) return;
        index = matches.FindIndex(i => i >= starts![Offset]);
        if (index < 0) index = 0;
        if (jump) RevealMatch();
    }

    private void RevealMatch()
    {
        int row = Array.BinarySearch(starts!, matches[index]);
        row = row >= 0 ? row : Math.Max(0, ~row - 1);
        if (row < Offset || row >= Offset + height) ScrollTo(row - height / 3);
    }

    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (Page == null || previous != Document || !Enabled) return false;
        if (input is MouseInput m)
        {
            if (m.Modifiers.HasFlag(ConsoleModifiers.Control) && m.WheelDelta != 0 && double.IsFinite(m.WheelDelta))
            { ZoomTo(Zoom * Math.Pow(2, Math.Clamp(m.WheelDelta, -30, 30) / 6), m.X, m.Y); return true; }
            if (m.Kind == MouseKind.WheelDown || m.Kind == MouseKind.WheelUp)
            { ScrollTo(Offset + wheel.Consume(-m.WheelDelta, WheelLines)); return true; }
            if (m.Kind == MouseKind.Press && m.Button == 0)
            {
                int hit = hits.FindLastIndex(h => h.Area.Contains(m.X, m.Y));
                if (hit >= 0)
                {
                    var action = hits[hit];
                    if (action.Code != null) CopyRequested?.Invoke(action.Code);
                    else if (action.Target is { } target)
                    {
                        if (!target.StartsWith('#') || !JumpTo(target)) LinkClicked?.Invoke(target);
                    }
                    else if (action.Image != null) ImageClicked?.Invoke(action.Image);
                    return true;
                }
                IndexText();
                dragging = true;
                anchor = cursor = Point(m.X, m.Y);
                if (context.ClickCount >= 2)
                {
                    bool line = context.ClickCount >= 3;
                    while (anchor > 0 && logical![anchor - 1] != '\n' && (line || !char.IsWhiteSpace(logical[anchor - 1]))) anchor--;
                    while (cursor < logical!.Length && logical[cursor] != '\n' && (line || !char.IsWhiteSpace(logical[cursor]))) cursor++;
                    dragging = false;
                }
                return true;
            }
            if (dragging && m.Kind is MouseKind.Move or MouseKind.Release)
            {
                cursor = Point(m.X, m.Y);
                if (m.Kind == MouseKind.Release) dragging = false;
                return true;
            }
            return false;
        }
        if (input is not KeyInput key || key.Alt) return false;
        if (key is { Control: true, Key: ConsoleKey.D0 }) { ZoomTo(1); return true; }
        if (!key.Control && key.Char is '+' or '-' or '=') { ZoomTo(Zoom * Math.Pow(2, (key.Char == '-' ? -1 : 1) / 6d)); return true; }
        if (key.Char is 'n' or 'N' && matches.Count > 0)
        {
            index = (index + (key.Char == 'n' ? 1 : -1) + matches.Count) % matches.Count;
            RevealMatch(); return true;
        }
        if (key.Char == 'y' || (key.Control && key.Key == ConsoleKey.C && anchor != cursor))
        {
            var code = Page.Rows.Skip(Offset).Take(height).FirstOrDefault(r => r.Code != null)?.Code;
            if (anchor != cursor) CopyRequested?.Invoke(Selection);
            else if (code != null) CopyRequested?.Invoke(code);
            return true;
        }
        if (key.Key == ConsoleKey.Escape && (anchor >= 0 || query.Length > 0))
        { anchor = cursor = -1; Find(""); return true; }
        if (key.Control) return false;
        int page = Math.Max(1, height - 2);
        int dest = key.Key switch
        {
            ConsoleKey.Home => 0, ConsoleKey.End => LineCount,
            ConsoleKey.DownArrow or ConsoleKey.J => Offset + 1,
            ConsoleKey.UpArrow or ConsoleKey.K => Offset - 1,
            ConsoleKey.PageUp => Offset - page,
            ConsoleKey.PageDown or ConsoleKey.Spacebar => Offset + page,
            _ => int.MinValue
        };
        if (dest == int.MinValue) return false;
        ScrollTo(dest); return true;
    }

    private int Point(int x, int y)
    {
        int i = Offset + y - viewport.Y;
        if (i < 0) return 0;
        if (i >= LineCount) return logical!.Length;
        var row = Page!.Rows[i];
        int col = x - viewport.X - row.Offset, at = 0;
        if (visual.TryGetValue(i, out var reordered))
        {
            int mapped = reordered.HitTest(col);
            at = mapped >= 0 ? mapped : col < 0 ? 0 : row.Text.Length;
        }
        else while (at < row.Text.Length && col > 0)
        {
            int n = StringInfo.GetNextTextElementLength(row.Text.AsSpan(at));
            col -= DisplayText.GraphemeWidth(row.Text.Substring(at, n));
            if (col < 0) break;
            at += n;
        }
        return starts![i] + Math.Max(0, at - row.Prefix);
    }

    public override void Draw(Frame f, Rect area)
    {
        if (area.IsEmpty) return;
        Register(f, area);
        f.Input.Describe(Id, "Document", Id);
        viewport = area;
        height = area.Height;
        var canvas = f.Canvas;
        var pixels = f.CellSize ?? new CellPixels(10, 20);
        int rows = Options.MaximumImageRows > 0 ? Options.MaximumImageRows : MarkdownOptions.AutomaticImageRows(height);
        var opts = Options with
        {
            Ascii = canvas.Ascii,
            MaximumImageRows = (int)Math.Clamp(Math.Round(rows * Zoom), 1, 128),
            ImageZoom = Options.ImageZoom * Zoom,
            CellAspect = canvas.NativeImages ? f.Geometry.Aspect : 2,
            ScaledTitles = !f.Snapshot && !canvas.Ascii && (Options.ScaledTitles || f.Reports?.TextSizing?.Scale == true)
        };
        if (Page == null || previous != Document || measured != opts || Page.Columns != area.Width)
        {
            int source = SourceLine;
            bool keep = previous == Document;
            var imageAnchor = keep && LineCount > 0 && Page!.Rows[Offset].Media.Count != 0 ? Page.Rows[Offset].Media[0] : (MarkdownPlacement?)null;
            var oldText = logical;
            logical = null; starts = null;
            Page = Document.Layout(area.Width, opts);
            measured = opts;
            previous = Document;
            if (keep) GoToSourceLine(source); else ScrollTo(0);
            if (keep && zoomAnchor is { } targetAnchor)
            {
                int occurrence = targetAnchor.Occurrence;
                for (int i = 0; i < LineCount && occurrence >= 0; i++)
                    foreach (var slot in Page.Rows[i].Media)
                        if (slot.Area.Y == 0 && slot.Image == targetAnchor.Image && occurrence-- == 0)
                            ScrollTo(i + (int)(targetAnchor.Fraction * slot.Area.Height) - targetAnchor.ScreenRow);
            }
            else if (imageAnchor is { } anchorImage)
            {
                for (int i = Offset; i < LineCount; i++)
                {
                    if (Page.Rows[i].SourceLine != source && Page.Rows[i].JoinedSource?.Line != source) continue;
                    var target = Page.Rows[i].Media.FirstOrDefault(item => item.Area.Y == 0 && item.Image == anchorImage.Image);
                    if (target.Image == null) continue;
                    ScrollTo(i - anchorImage.Area.Y * target.Area.Height / anchorImage.Area.Height);
                    break;
                }
            }
            if (keep && anchor >= 0) IndexText();
            if (!keep || oldText != logical) { dragging = false; anchor = cursor = -1; }
            Match(!keep);
        }
        zoomAnchor = null;
        ScrollTo(Offset);
        hits.Clear(); visual.Clear(); HoveredLink = null;
        canvas.PushClip(area);
        try
        {
            canvas.Fill(area, opts.Theme.Background);
            int last = Math.Min(LineCount, Offset + height);
            for (int i = Offset; i < last; i++)
            {
                var row = Page.Rows[i];
                if (row.Background is { } paper) canvas.Fill(area.X + row.Offset, area.Y + i - Offset, row.Width, 1, paper);
                if (row.HeadingLevel != 0)
                    f.Semantics?.Add($"{Id}/heading/{i}", Role.Text, row.Text, area.Row(i - Offset), parentId: Id);
                if (row.Runs.Count > 0) Paint(f, i, row, opts.Theme);
            }
            for (int i = Offset; i < last; i++)
            {
                var row = Page.Rows[i];
                foreach (var media in row.Media)
                {
                    var r = media.Area;
                    if (i != Offset && r.Y != 0) continue;
                    var box = r with { X = area.X + row.Offset + r.X, Y = area.Y + i - Offset + r.Y };
                    hits.Add((box.Intersect(area), media.Image.Link, null, media.Image));
                    f.Semantics?.Add($"{Id}/media/{i + r.Y}/{r.X}", Role.Image, media.Image.Alt, box,
                        actions: SemanticAction.Click, parentId: Id, controlId: Id);
                    if (ResolveImage?.Invoke(media.Image) is { } image && !canvas.Ascii)
                        DocumentImage.Draw(canvas, box, image, pixels, f.NativeProtocol, opts.Theme.Background);
                    else
                    {
                        var label = DisplayText.Truncate(media.Image.Alt, box.Width, canvas.Ascii);
                        canvas.Text(box.X + Math.Max(0, (box.Width - DisplayText.Width(label)) / 2), box.Y + box.Height / 2,
                            label, opts.Theme.Muted, CellStyle.Italic, box.Width);
                    }
                }
            }
        }
        finally { canvas.PopClip(); }
    }

    private void Paint(Frame f, int i, MarkdownRow row, Theme theme)
    {
        int x = viewport.X + row.Offset, y = viewport.Y + i - Offset;
        var canvas = f.Canvas;
        if (row.Scaled && matches.Count == 0 && anchor == cursor && canvas.TryScaledText(x, y, row.Text, 2, theme.Text, theme.Background)) return;
        if (row.Code != null && row.Width >= 16)
        {
            var button = new Rect(x + row.Width - 7, y, 7, 1);
            hits.Add((button, null, row.Code, null));
            f.Semantics?.Add($"{Id}/copy/{i}", Role.Button, "Copy code", button, actions: SemanticAction.Click, parentId: Id, controlId: Id);
        }
        int position = 0;
        if (Bidirectional && !canvas.StrictAscii && Bidi.NeedsLayout(row.Text))
        {
            var layout = Bidi.Layout(row.Text);
            visual[i] = layout;
            var ends = new int[row.Runs.Count];
            for (int n = 0; n < ends.Length; n++) ends[n] = (n == 0 ? 0 : ends[n - 1]) + row.Runs[n].Text.Length;
            foreach (var cluster in layout.Clusters)
            {
                int n = Array.FindIndex(ends, end => end > cluster.LogicalIndex);
                if (n >= 0) Piece(row.Runs[n], cluster.Text, cluster.LogicalIndex, cluster.Column);
            }
            return;
        }
        int col = 0;
        foreach (var run in row.Runs)
        {
            if (matches.Count == 0 && anchor == cursor) col += Piece(run, run.Text, position, col);
            else
            {
                var elements = StringInfo.GetTextElementEnumerator(run.Text);
                while (elements.MoveNext()) col += Piece(run, elements.GetTextElement(), position + elements.ElementIndex, col);
            }
            position += run.Text.Length;
        }

        int Piece(MarkdownRun run, string text, int offset, int column)
        {
            var ink = run.Ink;
            var paper = run.Background;
            string? url = null;
            if (run.Link is { } target)
            {
                var rect = new Rect(x + column, y, DisplayText.Width(text), 1);
                hits.Add((rect, target, null, null));
                if (rect.Contains(f.Input.MouseX, f.Input.MouseY)) { HoveredLink = target; paper = theme.Surface; }
                if (Uri.TryCreate(target, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto") url = uri.AbsoluteUri;
            }
            if (starts != null && offset >= row.Prefix)
            {
                int loc = starts[i] + offset - row.Prefix;
                int hit = matches.BinarySearch(loc);
                if (hit < 0) hit = ~hit - 1;
                if (hit >= 0 && loc < matches[hit] + query.Length) { ink = theme.Background; paper = hit == index ? theme.Warning : theme.Secondary; }
                if (loc >= Math.Min(anchor, cursor) && loc < Math.Max(anchor, cursor)) { ink = theme.Background; paper = theme.Primary; }
            }
            return canvas.Text(x + column, y, text, ink, run.Style, row.Width - column, paper, url);
        }
    }
}

public static class DocumentImage
{
    /// <summary>Scale to the full slot, then crop against the viewport. A tall slot never
    /// changes the image's aspect ratio or sampling pitch as it scrolls.</summary>
    public static void Draw(Canvas canvas, Rect slot, RgbImage image, CellPixels pixels, ImageProtocol? protocol, Rgb paper, bool terminalBackground = false)
    {
        var active = canvas.NativeImages && !canvas.Ascii && pixels.IsValid ? protocol ?? ImageProtocol.Sixel : (ImageProtocol?)null;
        var fitted = ImageGeometry.Fit(slot, image.Width, image.Height, active, pixels);
        if (!fitted.Intersect(canvas.Clip).IsEmpty) canvas.ImageWindow(fitted, image, pixels, ImageFit.Contain, paper, terminalBackground);
    }
}
