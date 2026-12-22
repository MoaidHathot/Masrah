using Masrah.Imaging.Stb;
using Masrah.Markdown;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Masrah.Playground;

/// <summary>A self-contained reader: the Gallery is the actual Markdown from the repository.</summary>
public sealed class Folio : Scene
{
    private const string Sample = """
        # Field notes · مسرح

        A reading room for **Markdown**. Follow the [gallery](#gallery) or [skip to the notes](#notes).
        Drag to select a passage, or click a picture for a closer look.

        > [!TIP]
        > Try resizing the terminal. Wide plates share a row; narrow pages stack them.

        """;

    private const string Notes = """

        ## Notes

        The same page supports *emphasis*, `inline code`, ~~deletions~~, and water: 水.

        ```diff
        - var page = new MarkdownView("page", text);
        + var page = new MarkdownReader("page", text);
        ```

        - [x] Measure the document in terminal columns
        - [x] Keep the original words through a soft wrap
        - [ ] Take another trip through the [gallery](#gallery)

        | Article | Medium | Edition |
        | :--- | :---: | ---: |
        | Soundings | Ocean | 01 |
        | Lanterns of Acre | Light | 02 |
        | Prism Relay | Glass | 03 |
        """;

    private readonly MarkdownReader reader;
    private readonly Dictionary<string, RgbImage?> images = [];
    private readonly Dictionary<string, (string Path, MediaInfo Info)> local = [];
    private readonly Dictionary<MediaRequest, Task<RgbImage>> loading = [];
    private readonly HashSet<MediaRequest> unavailable = [];
    private readonly StbDecoder decoder = new();
    private MediaPipeline? pipeline;
    private CancellationToken sceneToken;
    private bool immediate;
    private string rootDirectory = "";
    private MarkdownImage? opening;
    private long previewRevision;
    private double previewTime;
    private readonly TextField search = new(128);
    private SourceWindow? source;
    private bool embedded = true;
    private bool finding, split;
    private int? configuredWidth;
    private bool alternateWidth;
    private RgbImage? focused;
    private readonly ImageInspector inspector = new();
    private string? message;
    private string? path;
    private MarkdownFile? file;
    private MarkdownEditor? editor;
    private string original = "";
    private bool confirm, preview, oldSplit;
    private int followLine;
    private readonly List<MarkdownImage> gallery = [];

    public Folio()
    {
        using var input = new StreamReader(typeof(Folio).Assembly.GetManifestResourceStream("Folio.README.md")!);
        var readme = input.ReadToEnd();
        int begin = readme.IndexOf("## Gallery", StringComparison.Ordinal);
        int end = readme.IndexOf("### Lanterns of Acre", StringComparison.Ordinal);
        var text = Sample + "\n" + readme[begin..end] + Notes;
        reader = new MarkdownReader("folio", text) { Bidirectional = true, ResolveImage = Resolve };
        reader.ImageClicked += image => OpenImage(image);
        reader.LinkClicked += url => message = url;
        reader.CopyRequested += code =>
        {
            if (Console.IsOutputRedirected || code.Length > 64_000) { message = "Selection unavailable for terminal copy"; return; }
            Console.Write(Clipboard.ClipboardService.TerminalCopy(code, !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TMUX")), 256_000));
            message = $"Copy requested · {code.Length} characters · Esc to dismiss";
        };
    }

    private RgbImage? Resolve(MarkdownImage image)
    {
        if (images.TryGetValue(image.Source, out var cached)) return cached;
        if (!embedded)
        {
            if (!local.TryGetValue(image.Source, out var item)) return null;
            int size = image == opening ? 4096 : 1200;
            var request = new MediaRequest(image.Source, size, size, reader.Options.Theme.Background);
            if (unavailable.Contains(request)) return null;
            pipeline ??= new(decoder, new(96 << 20));
            if (pipeline.TryGet(request, out var result)) return result;
            if (!loading.TryGetValue(request, out var task))
            {
                loading.Add(request, task = pipeline.LoadAsync(request, async token =>
                {
                    if (ResolveFile(rootDirectory, image.Source) != item.Path) throw new IOException("Image path changed.");
                    await using var file = new FileStream(item.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, true);
                    if (file.Length is 0 or > 10485760) throw new InvalidDataException("Image too large.");
                    var bytes = new byte[(int)file.Length];
                    await file.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
                    return bytes;
                }, cancellationToken: sceneToken));
                _ = task.ContinueWith(t => { _ = t.Exception; Stage.Invalidate(); }, CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
            if (immediate)
            {
                try { return task.GetAwaiter().GetResult(); }
                catch (Exception e) when (e is not OutOfMemoryException) { unavailable.Add(request); return null; }
                finally { loading.Remove(request); }
            }
            return null;
        }
        using var input = typeof(Folio).Assembly.GetManifestResourceStream("Folio." + Path.GetFileName(image.Source));
        if (input == null) return null;
        using var bytes = new MemoryStream();
        input.CopyTo(bytes);
        return images[image.Source] = StbImage.TryDecode(bytes.ToArray());
    }

    private static string? ResolveFile(string root, string url)
    {
        string relative = Uri.UnescapeDataString(url.Split('#', '?')[0]);
        if (Path.IsPathRooted(relative) || relative.Contains(':')) return null;
        string file = root;
        foreach (var part in relative.Replace('\\', '/').Split('/'))
        {
            if (part is "" or ".") continue;
            if (part == "..") return null;
            file = Path.Combine(file, part);
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) return null;
        }
        return File.Exists(file) && new FileInfo(file).Length <= 10 * 1024 * 1024 ? file : null;
    }

    // Offline demo policy: only read local, bounded images below the explicitly opened file.
    // Discovery is outside the render callback. The reusable control itself never opens a URI.
    public void Load(string path, bool editable = true)
    {
        string full = Path.GetFullPath(path);
        this.path = editable ? full : null;
        rootDirectory = Path.GetDirectoryName(full)!;
        var doc = Markdown.MarkdownDocument.FromFile(full);
        reader.Document = doc;
        source = null;
        embedded = false;
        images.Clear(); local.Clear(); unavailable.Clear(); loading.Clear();
        if (pipeline != null) { _ = pipeline.DisposeAsync(); pipeline = null; }
        foreach (var url in doc.Tree.Descendants<LinkInline>().Where(i => i.IsImage).Select(i => i.Url).Distinct())
        {
            if (string.IsNullOrEmpty(url) || Uri.TryCreate(url, UriKind.Absolute, out _)) continue;
            if (local.Count >= 1024) break;
            try
            {
                if (ResolveFile(rootDirectory, url) is not { } file) continue;
                using var stream = File.OpenRead(file);
                local[url] = (file, decoder.Probe(stream));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or OverflowException) { }
        }
        reader.Options = reader.Options with { AspectRatio = p => local.TryGetValue(p.Source, out var item) ? item.Info.AspectRatio : 0 };
    }

    public override void Leave()
    {
        if (pipeline != null) { _ = pipeline.DisposeAsync(); pipeline = null; }
        loading.Clear(); focused = null; opening = null; inspector.Reset();
    }

    public void Configure(int? width, int? imageRows)
    {
        configuredWidth = width;
        reader.Options = reader.Options with { MaximumImageRows = imageRows ?? 0 };
    }

    private void OpenImage(MarkdownImage? selected = null)
    {
        if (reader.Page == null) return;
        selected ??= reader.Page.Rows.Skip(reader.Offset).SelectMany(r => r.Media).FirstOrDefault().Image;
        if (selected == null) return;
        gallery.Clear();
        var known = new HashSet<string>();
        foreach (var item in reader.Page.Rows.SelectMany(r => r.Media))
            if (item.Area.Y == 0 && (embedded || local.ContainsKey(item.Image.Source)) && known.Add(item.Image.Source)) gallery.Add(item.Image);
        opening = selected;
        focused = Resolve(opening);
        inspector.Reset();
    }

    private void BeginEditing()
    {
        try
        {
            original = reader.Source;
            file = path == null ? null : MarkdownFile.Open(path, Path.GetDirectoryName(path)!, original);
            editor = new MarkdownEditor(original, reader.SourceLine);
            previewRevision = 0;
            oldSplit = split; split = true;
            message = null; confirm = preview = false;
            followLine = editor.Line;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { message = ex.Message; }
    }

    private bool Save()
    {
        if (file == null) { message = "Scratch only · open --document to save"; return false; }
        try
        {
            file.Save(editor!.Text);
            original = file.Text;
            editor.MarkSaved();
            message = "Saved";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { message = "Save failed: " + ex.Message; return false; }
    }

    private void FinishEditing()
    {
        followLine = editor!.Line;
        reader.Source = original;
        editor.Dispose(); editor = null; source = null; message = null; split = oldSplit; confirm = preview = false;
        if (path != null && file?.IsCurrent() == false)
        {
            try { reader.Source = file.ReadCurrent(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { message = ex.Message; }
        }
        file = null;
    }

    public bool HandleModal(InputEvent input)
    {
        if (opening != null)
        {
            if (inspector.Camera.Zoom > 1 || input is not KeyInput { Key: ConsoleKey.LeftArrow or ConsoleKey.RightArrow })
                if (inspector.Handle(input)) return true;
            if (input is KeyInput k)
            {
                int step = k.Key switch { ConsoleKey.N or ConsoleKey.RightArrow or ConsoleKey.PageDown => 1,
                    ConsoleKey.P or ConsoleKey.LeftArrow or ConsoleKey.PageUp => -1, _ => 0 };
                if (step != 0 && gallery.Count != 0)
                {
                    int index = gallery.FindIndex(m => m.Source == opening.Source);
                    opening = gallery[(index + gallery.Count + step) % gallery.Count];
                    focused = Resolve(opening);
                }
                else if (k.Key is ConsoleKey.Escape or ConsoleKey.V or ConsoleKey.Q) { opening = null; focused = null; }
                else return true;
                inspector.Reset();
            }
            return true;
        }
        if (editor == null) return false;
        if (confirm)
        {
            if (input is KeyInput action)
            {
                if (action.Key == ConsoleKey.Escape) confirm = false;
                if (action.Key == ConsoleKey.D) FinishEditing();
                if (action.Key == ConsoleKey.S) { confirm = false; if (Save()) FinishEditing(); }
            }
            return true;
        }
        if (input is KeyInput key)
        {
            if (key.Key == ConsoleKey.Escape || key is { Control: true, Key: ConsoleKey.C })
            {
                if (preview) preview = false;
                else if (editor.Modified) confirm = true;
                else FinishEditing();
                return true;
            }
            if (key.Key == ConsoleKey.F2 || key is { Control: true, Key: ConsoleKey.S }) { Save(); return true; }
            if (key.Key == ConsoleKey.F4 || key is { Control: true, Key: ConsoleKey.P }) { preview = !preview; return true; }
        }
        if (preview) return input is not KeyInput { Key: ConsoleKey.PageDown or ConsoleKey.PageUp or ConsoleKey.UpArrow or ConsoleKey.DownArrow or ConsoleKey.Home or ConsoleKey.End };
        if (editor.Handle(input)) { message = null; followLine = editor.Line; }
        return true;
    }

    public bool Close()
    {
        if (!finding && focused == null && message == null) return false;
        finding = false; opening = null; focused = null; message = null; Stage.Input.Focus(reader.Id); return true;
    }
    public override void OnKey(KeyInput key)
    {
        if (key.Key == ConsoleKey.Escape) { Close(); return; }
        if (focused != null) { focused = null; return; }
        if (finding) return;
        if (key.Char == '/' || key.Key == ConsoleKey.F3) { finding = true; search.Set(""); }
        if (key.Char == 'v') { OpenImage(); return; }
        if (key.Key == ConsoleKey.V) { split = !split; message = null; }
        if (key.Key == ConsoleKey.I) BeginEditing();
        if (key.Key == ConsoleKey.W) { alternateWidth = !alternateWidth; message = null; }
        if (key.Key == ConsoleKey.T) reader.Options = reader.Options with { Theme = reader.Options.Theme == MarkdownThemes.GitHubDark ? MarkdownThemes.GitHubLight : MarkdownThemes.GitHubDark };
        if (key.Key == ConsoleKey.Q) Stage.Quit();
    }

    public override void Draw(Frame f)
    {
        immediate = f.Snapshot || !f.Capabilities.Interactive;
        sceneToken = f.SceneToken;
        if (loading.Count != 0)
            foreach (var work in loading.Where(kv => kv.Value.IsCompleted).ToArray())
            {
                if (!work.Value.IsCompletedSuccessfully) unavailable.Add(work.Key);
                else if (opening?.Source == work.Key.Id && work.Key.Width == 4096) focused = work.Value.Result;
                loading.Remove(work.Key);
            }
        var c = f.Canvas;
        var t = reader.Options.Theme;
        c.Fill(f.Bounds, t.Background);
        if (c.Width < 12 || c.Height < 5) return;
        var area = f.Bounds.Row(2, Math.Max(1, c.Height - (finding ? 7 : 4)));
        if (opening != null)
        {
            focused ??= Resolve(opening);
            if (focused != null) inspector.Draw(f, area, focused);
            else f.Text(area, loading.Count > 0 ? "Loading…" : "Image unavailable", t.Muted);
            f.Text(f.Bounds.Row(c.Height - 1), $"  {gallery.FindIndex(m => m.Source == opening.Source) + 1}/{gallery.Count}  {inspector.Camera.Zoom * 100:F0}%   wheel/+/- zoom   drag pan   0 fit   1 original   p/n previous/next   Esc return", t.Primary);
            return;
        }
        var (paper, code) = split && !preview && area.Width >= 64 ? area.SplitLeft(area.Width / 2, 2) : (area, default(Rect));
        if (editor != null)
        {
            // Serialize a large draft only after a quiet interval, never on every input event.
            if (previewRevision != editor.Revision)
            {
                previewRevision = editor.Revision;
                previewTime = f.Elapsed.TotalSeconds + (editor.Document.Length >= 32768 && !immediate ? .12 : 0);
            }
            if (previewTime > f.Elapsed.TotalSeconds && !preview) f.RedrawAfter(TimeSpan.FromSeconds(previewTime - f.Elapsed.TotalSeconds));
            else if (reader.Source != editor.Text) reader.Source = editor.Text;
            if (code.IsEmpty && !preview) { code = area; paper = default; }
        }
        int cap = configuredWidth ?? paper.Width - 2 * Math.Clamp((paper.Width - 40) / 32, 0, 4);
        if (alternateWidth) cap = configuredWidth is > 0 ? 0 : Math.Min(100, Math.Max(20, paper.Width * 4 / 5));
        if (reader.Options.ReadingWidth != cap) reader.Options = reader.Options with { ReadingWidth = cap };
        if (!paper.IsEmpty)
        {
            f.Widget(reader, paper);
            if (followLine != 0)
            {
                int old = reader.Offset;
                reader.GoToSourceLine(followLine);
                followLine = 0;
                if (old != reader.Offset) f.RedrawAfter(TimeSpan.Zero);
            }
        }
        if (!code.IsEmpty)
        {
            if (editor != null) editor.Draw(c, code, t, c.Ascii);
            else (source ??= new SourceWindow(reader.Source)).Paint(c, code, t, reader.SourceLine, c.Ascii);
        }
        if (finding)
        {
            f.Input.Focus("find");
            bool done = f.Field("find", f.Bounds.Row(c.Height - 5, 4), search, "Find in document");
            if (reader.Query != search.Text) { reader.Find(search.Text); f.RedrawAfter(TimeSpan.Zero); }
            if (done) { Close(); f.RedrawAfter(TimeSpan.Zero); }
        }
        int width = cap > 0 ? Math.Min(cap, paper.Width) : paper.Width;
        string label = reader.HoveredLink ?? message ?? (split && code.IsEmpty ? "  Source preview needs 64 columns" : reader.Query.Length > 0 ? $" {reader.MatchNumber}/{reader.MatchCount}   n/N next/previous   Esc clear" :
            c.Width >= 103 ? $"  Folio    / find    V source    i edit    v image    +/- {reader.Zoom * 100:F0}%    w width {width}    t theme    q quit" : "  / find   V source   i edit   v image   q quit");
        if (editor != null) label = confirm ? (file == null ? "  D discard scratch   Esc cancel" : "  Unsaved   S save   D discard   Esc cancel") :
            preview ? "  PREVIEW   Ctrl+P return" : $"  EDIT{(editor.Modified ? "*" : "")} {editor.Line}:{editor.Column}   " +
            (message ?? (file == null ? "Scratch   Ctrl+P preview   Esc close" : "Ctrl+S save   Ctrl+Z/Y undo/redo   Ctrl+P preview   Esc close"));
        c.Fill(f.Bounds.Row(c.Height - 1), t.Surface);
        f.Text(f.Bounds.Row(c.Height - 1), DisplayText.Truncate(label, c.Width), t.Muted);
    }
}
