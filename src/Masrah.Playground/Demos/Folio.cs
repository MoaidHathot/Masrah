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
    private readonly TextField search = new(128);
    private SourceWindow? source;
    private bool embedded = true;
    private bool finding, split;
    private int? configuredWidth;
    private bool alternateWidth;
    private RgbImage? focused;
    private string? message;
    private string? path;
    private MarkdownFile? file;
    private MarkdownEditor? editor;
    private string original = "";
    private bool confirm, preview, oldSplit;
    private int followLine;
    private readonly List<RgbImage> gallery = [];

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
            Console.Write($"\e]52;c;{Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(code))}\a");
            message = $"Copy requested · {code.Length} characters · Esc to dismiss";
        };
    }

    private RgbImage? Resolve(MarkdownImage image)
    {
        if (images.TryGetValue(image.Source, out var cached)) return cached;
        if (!embedded) return null;
        using var input = typeof(Folio).Assembly.GetManifestResourceStream("Folio." + Path.GetFileName(image.Source));
        if (input == null) return null;
        using var bytes = new MemoryStream();
        input.CopyTo(bytes);
        return images[image.Source] = StbImage.TryDecode(bytes.ToArray());
    }

    // Offline demo policy: only read local, bounded images below the explicitly opened file.
    // Discovery is outside the render callback. The reusable control itself never opens a URI.
    public void Load(string path, bool editable = true)
    {
        string full = Path.GetFullPath(path);
        this.path = editable ? full : null;
        string root = Path.GetDirectoryName(full)!;
        var doc = Markdown.MarkdownDocument.FromFile(full);
        reader.Document = doc;
        source = null;
        embedded = false;
        images.Clear();
        long budget = 24_000_000;
        foreach (var url in doc.Tree.Descendants<LinkInline>().Where(i => i.IsImage).Select(i => i.Url).Distinct())
        {
            if (string.IsNullOrEmpty(url) || Uri.TryCreate(url, UriKind.Absolute, out _)) continue;
            if (images.Count == 48 || budget <= 0) break;
            try
            {
                string relative = Uri.UnescapeDataString(url.Split('#', '?')[0]);
                if (Path.IsPathRooted(relative) || relative.Contains(':')) continue;
                string file = root;
                foreach (var part in relative.Replace('\\', '/').Split('/'))
                {
                    if (part is "" or ".") continue;
                    if (part == "..") { file = ""; break; }
                    file = Path.Combine(file, part);
                    if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) { file = ""; break; }
                }
                if (!File.Exists(file) || new FileInfo(file).Length > 10 * 1024 * 1024) continue;
                if (StbImage.TryDecode(File.ReadAllBytes(file)) is not { } image) continue;
                budget -= (long)image.Width * image.Height;
                if (budget >= 0) images[url] = image;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { }
        }
        reader.Options = reader.Options with { AspectRatio = p => images.TryGetValue(p.Source, out var img) && img != null ? (double)img.Width / img.Height : 0 };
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
        foreach (var item in reader.Page.Rows.SelectMany(r => r.Media))
            if (item.Area.Y == 0 && Resolve(item.Image) is { } image && !gallery.Contains(image)) gallery.Add(image);
        focused = Resolve(selected);
    }

    private void BeginEditing()
    {
        try
        {
            original = reader.Source;
            file = path == null ? null : MarkdownFile.Open(path, Path.GetDirectoryName(path)!, original);
            editor = new MarkdownEditor(original, reader.SourceLine);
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
        editor = null; source = null; message = null; split = oldSplit; confirm = preview = false;
        if (path != null && file?.IsCurrent() == false)
        {
            try { reader.Source = file.ReadCurrent(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { message = ex.Message; }
        }
        file = null;
    }

    public bool HandleModal(InputEvent input)
    {
        if (focused != null)
        {
            if (input is KeyInput k)
            {
                int step = k.Key switch { ConsoleKey.N or ConsoleKey.RightArrow or ConsoleKey.PageDown => 1,
                    ConsoleKey.P or ConsoleKey.LeftArrow or ConsoleKey.PageUp => -1, _ => 0 };
                if (step != 0 && gallery.Count != 0) focused = gallery[(gallery.IndexOf(focused) + gallery.Count + step) % gallery.Count];
                else focused = null;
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
        finding = false; focused = null; message = null; Stage.Input.Focus(reader.Id); return true;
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
        var c = f.Canvas;
        var t = reader.Options.Theme;
        c.Fill(f.Bounds, t.Background);
        if (c.Width < 12 || c.Height < 5) return;
        var area = f.Bounds.Row(2, Math.Max(1, c.Height - (finding ? 7 : 4)));
        if (focused != null)
        {
            f.Image(area, focused, matte: t.Background);
            f.Text(f.Bounds.Row(c.Height - 1), $"  {gallery.IndexOf(focused) + 1}/{gallery.Count}   p/n previous/next   Esc return", t.Primary);
            return;
        }
        var (paper, code) = split && !preview && area.Width >= 64 ? area.SplitLeft(area.Width / 2, 2) : (area, default(Rect));
        if (editor != null)
        {
            if (reader.Source != editor.Text) reader.Source = editor.Text;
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
            c.Width >= 86 ? $"  Folio    / find    V source    i edit    v image    w width {width}    t theme    q quit" : "  / find   V source   i edit   v image   q quit");
        if (editor != null) label = confirm ? (file == null ? "  D discard scratch   Esc cancel" : "  Unsaved   S save   D discard   Esc cancel") :
            preview ? "  PREVIEW   Ctrl+P return" : $"  EDIT{(editor.Modified ? "*" : "")} {editor.Line}:{editor.Column}   " +
            (message ?? (file == null ? "Scratch   Ctrl+P preview   Esc close" : "Ctrl+S save   Ctrl+Z/Y undo/redo   Ctrl+P preview   Esc close"));
        c.Fill(f.Bounds.Row(c.Height - 1), t.Surface);
        f.Text(f.Bounds.Row(c.Height - 1), DisplayText.Truncate(label, c.Width), t.Muted);
    }
}
