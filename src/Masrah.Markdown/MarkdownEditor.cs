namespace Masrah.Markdown;

/// <summary>Grapheme-aware source editor. The host decides when to preview, save or close.
/// Offsets are in the LF-normalized text. Document identity and file access belong to the host.</summary>
public sealed class MarkdownEditor
{
    public const int Capacity = 2_000_000;
    private readonly TextField buffer = new(Capacity, multiline: true) { PreserveTabs = true };
    private readonly int tabSize;
    private readonly Func<string, int>? width;
    private string saved, indexed = "";
    private SourceWindow? source;
    private Rect bounds;
    private int? preferred;
    private bool dragging;
    public string Text => buffer.Text;
    public int Cursor => buffer.Cursor;
    public string Selection => Text.Substring(buffer.SelectionStart, buffer.SelectionLength);
    public bool Modified => Text != saved;
    public int Line => Window.LineAt(Cursor) + 1;
    public int Column => Cursor - Window.StartOf(Line - 1) + 1;
    private SourceWindow Window
    {
        get
        {
            if (source == null || !ReferenceEquals(indexed, Text)) source = new(indexed = Text, tabSize, width);
            return source;
        }
    }

    public MarkdownEditor(string markdown, int line = 1, int tabSize = 4, Func<string, int>? width = null)
    {
        this.tabSize = tabSize; this.width = width;
        saved = markdown.ReplaceLineEndings("\n");
        if (saved.Length > Capacity) throw new ArgumentException("Document too large for live editing.");
        buffer.Set(saved);
        if (Text != saved) throw new ArgumentException("Document contains unsupported control characters. Opened read-only.");
        buffer.MoveTo(Window.StartOf(line - 1));
    }

    public void MarkSaved() => saved = Text;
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
                return Vertical(mouse.Kind == MouseKind.WheelUp ? -3 : 3, false);
            if (mouse.Kind == MouseKind.Press && mouse.Button == 0 && bounds.Contains(mouse.X, mouse.Y)) dragging = true;
            else if (mouse.Kind != MouseKind.Move || !dragging) return false;
            preferred = null;
            int offset = Window.Hit(mouse.Y - bounds.Y, mouse.X - bounds.X - Window.Digits - 3);
            if (mouse.Kind == MouseKind.Move || mouse.Modifiers.HasFlag(ConsoleModifiers.Shift)) buffer.SelectTo(offset);
            else buffer.MoveTo(offset);
            return true;
        }
        if (input is KeyInput { Key: ConsoleKey.UpArrow or ConsoleKey.DownArrow or ConsoleKey.PageUp or ConsoleKey.PageDown } arrow)
        {
            int delta = arrow.Key is ConsoleKey.UpArrow or ConsoleKey.PageUp ? -1 : 1;
            if (arrow.Key is ConsoleKey.PageUp or ConsoleKey.PageDown) delta *= Math.Max(1, bounds.Height - 2);
            return Vertical(delta, arrow.Shift);
        }
        preferred = null;
        if (input is PasteInput paste) return Insert(paste.Text);
        if (input is not KeyInput key) return false;
        if (key.Key == ConsoleKey.Tab) return Insert("\t");
        if (key.Control && key.Key is ConsoleKey.K or ConsoleKey.U)
        {
            if (buffer.SelectionLength == 0)
                buffer.SelectTo(key.Key == ConsoleKey.K ? Window.EndOf(Line - 1) : Window.StartOf(Line - 1));
            if (buffer.SelectionLength > 0) buffer.Handle(new KeyInput(ConsoleKey.Delete), 0);
            return true;
        }
        if (key.Key == ConsoleKey.Enter) return Insert("\n");
        if (key.IsText && key.AssociatedText != null) return Insert(key.AssociatedText);
        if (key.IsText && Text.Length == Capacity && buffer.SelectionLength == 0) return false;
        return buffer.Handle(key, 0);
    }

    private bool Insert(string value)
    {
        if (value.Length > Capacity - Text.Length + buffer.SelectionLength) return false;
        buffer.Insert(value, 0);
        return true;
    }

    private bool Vertical(int delta, bool selecting)
    {
        int offset = Window.Vertical(Cursor, delta, Math.Max(1, bounds.Width - Window.Digits - 4), ref preferred);
        if (selecting) buffer.SelectTo(offset); else buffer.MoveTo(offset);
        return true;
    }
}
