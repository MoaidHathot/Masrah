namespace Masrah.Markdown;

/// <summary>Grapheme-aware source editor. The host decides when to preview, save or close.
/// Offsets are in the LF-normalized text. Document identity and file access belong to the host.</summary>
public sealed class MarkdownEditor : IDisposable
{
    public const int Capacity = 2_000_000;
    private readonly DocumentCursor buffer;
    private TextSnapshot saved;
    private readonly SourceWindow Window;
    private WheelAccumulator wheel;
    private Rect bounds;
    private int? preferred;
    private bool dragging;
    public TextBuffer Document { get; }
    public long Revision => Document.Revision;
    public string Text => Document.Text;
    public DocumentCursor Caret => buffer;
    public int Cursor => buffer.Cursor;
    public string Selection => Document.Snapshot.GetText(buffer.SelectionStart, buffer.SelectionLength);
    public bool Modified => Document.Snapshot != saved && (Document.Length != saved.Length || !SameContent());
    private TextSnapshot? compared;
    private bool equal;
    private bool SameContent()
    {
        if (compared == Document.Snapshot) return equal;
        compared = Document.Snapshot;
        return equal = saved.ToString() == Text;
    }
    public int Line => Window.LineAt(Cursor) + 1;
    public int Column => Cursor - Window.StartOf(Line - 1) + 1;

    public MarkdownEditor(string markdown, int line = 1, int tabSize = 4, Func<string, int>? width = null)
        : this(new TextBuffer(markdown.ReplaceLineEndings("\n"), Capacity), line, tabSize, width) { }

    public MarkdownEditor(TextBuffer document, int line = 1, int tabSize = 4, Func<string, int>? width = null)
    {
        Document = document;
        saved = document.Snapshot;
        if (DocumentCursor.Clean(document.Text) != document.Text) throw new ArgumentException("Document contains unsupported control characters. Opened read-only.");
        buffer = new(document);
        Window = new(document.Snapshot, tabSize, width);
        document.Changed += Window.Rebind;
        buffer.MoveTo(Window.StartOf(line - 1));
    }

    public void Dispose() { Document.Changed -= Window.Rebind; buffer.Dispose(); }
    public void MarkSaved() { saved = Document.Snapshot; compared = null; }
    public void GoToLine(int number) { preferred = null; buffer.MoveTo(Window.StartOf(number - 1)); }
    public void Draw(Canvas canvas, Rect area, Theme theme, bool ascii = false)
    {
        bounds = area;
        Window.Paint(canvas, area, theme, Line, ascii, buffer);
    }

    public bool Handle(InputEvent input)
    {
        if (input is MouseInput mouse)
        {
            if (mouse.Kind == MouseKind.Release) { dragging = false; return true; }
            if (mouse.Kind is MouseKind.WheelUp or MouseKind.WheelDown)
                return Vertical(wheel.Consume(-mouse.WheelDelta), false);
            if (mouse.Kind == MouseKind.Press && mouse.Button == 0 && bounds.Contains(mouse.X, mouse.Y)) dragging = true;
            else if (mouse.Kind != MouseKind.Move || !dragging) return false;
            preferred = null;
            int offset = Window.Hit(mouse.Y - bounds.Y, mouse.X - bounds.X - Window.Digits - 3);
            if (mouse.Kind == MouseKind.Move || mouse.Modifiers.HasFlag(ConsoleModifiers.Shift)) buffer.SelectTo(offset);
            else buffer.MoveTo(offset);
            return true;
        }
        if (input is KeyInput { Kind: KeyEventKind.Release }) return false;
        if (input is KeyInput { Key: ConsoleKey.UpArrow or ConsoleKey.DownArrow or ConsoleKey.PageUp or ConsoleKey.PageDown } arrow)
        {
            int delta = arrow.Key is ConsoleKey.UpArrow or ConsoleKey.PageUp ? -1 : 1;
            if (arrow.Key is ConsoleKey.PageUp or ConsoleKey.PageDown) delta *= Math.Max(1, bounds.Height - 2);
            return Vertical(delta, arrow.Shift);
        }
        preferred = null;
        if (input is PasteInput paste) return buffer.Insert(paste.Text);
        if (input is not KeyInput key) return false;
        if (key.Control && key.Key is ConsoleKey.K or ConsoleKey.U)
        {
            if (buffer.SelectionLength == 0)
                buffer.SelectTo(key.Key == ConsoleKey.K ? Window.EndOf(Line - 1) : Window.StartOf(Line - 1));
            if (buffer.SelectionLength > 0) buffer.Handle(new KeyInput(ConsoleKey.Delete));
            return true;
        }
        return buffer.Handle(key);
    }

    private bool Vertical(int delta, bool selecting)
    {
        int offset = Window.Vertical(Cursor, delta, Math.Max(1, bounds.Width - Window.Digits - 4), ref preferred);
        if (selecting) buffer.SelectTo(offset); else buffer.MoveTo(offset);
        return true;
    }
}
