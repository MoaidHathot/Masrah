using System.Globalization;

namespace Masrah;

[Flags]
public enum CellStyle : byte
{
    None = 0, Bold = 1, Italic = 2, Underline = 4, Dim = 8, Strikethrough = 16, Reverse = 32,
    /// <summary>Use the terminal's default paper (including transparency) instead of an RGB background.</summary>
    DefaultBackground = 64
}

// A cell holds one terminal column. Wide graphemes (CJK, emoji) store their text in
// Cluster and mark the following cell as a continuation, which is never written.
public readonly record struct Cell(char Glyph, Rgb Foreground, Rgb Background, CellStyle Style = CellStyle.None,
    string? Link = null, string? Cluster = null)
{
    public const char Continuation = '\uFFFF';
    public bool IsContinuation => Glyph == Continuation;
}

public readonly partial record struct Rect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;
    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;

    public Rect Intersect(Rect other)
    {
        var x = Math.Max(X, other.X);
        var y = Math.Max(Y, other.Y);
        var right = Math.Min(Right, other.Right);
        var bottom = Math.Min(Bottom, other.Bottom);
        return new Rect(x, y, Math.Max(0, right - x), Math.Max(0, bottom - y));
    }

    public Rect Inset(int horizontal, int vertical) =>
        new(X + horizontal, Y + vertical, Math.Max(0, Width - 2 * horizontal), Math.Max(0, Height - 2 * vertical));
}

// A native (Sixel) image drawn over a block of cells after the text diff.
public readonly record struct ImagePlacement(int X, int Y, int Columns, int Rows, RgbImage Image,
    ImageFit Fit = ImageFit.Cover, Rgb Matte = default, float CornerRadius = 0)
{
    /// <summary>Measured extent between the two cell edges when the terminal's physical cell
    /// pitch is fractional. Sixel needs actual pixels; Kitty and iTerm2 use Columns and Rows.</summary>
    public (int Width, int Height)? SixelSize { get; init; }
    internal bool Artwork { get; init; }
    // Independent of the immutable frame image. Caption fragments inherit the
    // same identity, and replacing the tile grid starts a new color history.
    internal object? PaletteSeries { get; init; }
    internal RgbImage? PaletteSample { get; init; }
    // Windowed placements retain the original raster for transports that support source rectangles.
    internal RgbImage? WindowSource { get; init; }
    internal Rect SourcePixels { get; init; }
    public Rect Bounds => new(X, Y, Columns, Rows);
    public bool Contains(int x, int y) => x >= X && x < X + Columns && y >= Y && y < Y + Rows;
}

// A clickable area registered while drawing; the topmost (last added) wins.
public readonly record struct Hotspot(Rect Area, string Id, int Index = 0);

public enum BoxStyle { Rounded, Square, Heavy, Double }

public sealed partial class Canvas
{
    private readonly Stack<Rect> clips = new();
    private Rect clip;

    public Canvas(int width, int height)
    {
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        Cells = new Cell[checked(Width * Height)];
        clip = new Rect(0, 0, Width, Height);
        Clear(default);
    }

    public int Width { get; }
    public int Height { get; }
    public Cell[] Cells { get; }
    public bool Ascii { get; set; }
    /// <summary>When Ascii is on, keep Unicode in Text while using ASCII for Set, borders and artwork.</summary>
    public bool AsciiDecorationsOnly { get; set; }
    public bool StrictAscii => Ascii && !AsciiDecorationsOnly;
    public bool Monochrome { get; set; }
    /// <summary>Combine line connections when two boxes share an edge in the same cells.</summary>
    public bool MergeBorders { get; set; }
    /// <summary>Optional per-canvas override for ambiguous and emoji widths. Return 0, 1 or 2.</summary>
    public Func<string, int>? WidthPolicy { get; set; }
    /// <summary>Optional final transformation of logical text, e.g. Bidi.ForTerminal.</summary>
    public Func<string, string>? TextTransform { get; set; }
    public bool NativeImages { get; set; }
    public List<ImagePlacement> Images { get; } = [];
    public List<Hotspot> Hotspots { get; } = [];
    public Rect Bounds => new(0, 0, Width, Height);
    public Rect Clip => clip;

    internal (Rect Area, int Lines)? ScrollHint { get; private set; }
    /// <summary>Suggest an upward (positive) or downward scroll. The writer validates the
    /// entire overlap, including styles and links. Applies only to opt-in full-width text bands.</summary>
    public void HintScroll(Rect area, int lines)
    {
        ScrollHint = lines != 0 && area.X == 0 && area.Width == Width && area.Intersect(clip) == area && Math.Abs((long)lines) < area.Height
            ? (area, lines) : null;
    }

    public Cell this[int x, int y] => Cells[y * Width + x];

    public void Clear(Rgb background) => Clear(background, default, CellStyle.None);

    /// <summary>Start a fresh frame of uniformly styled spaces, including terminal-default paper.</summary>
    public void Clear(Rgb background, Rgb foreground, CellStyle style)
    {
        ResetArtwork();
        ScrollHint = null;
        Array.Fill(Cells, new Cell(' ', foreground, background, style));
        SizedRuns.Clear();
        Images.Clear();
        Hotspots.Clear();
        clips.Clear();
        clip = Bounds;
    }

    public void PushClip(Rect area)
    {
        clips.Push(clip);
        clip = clip.Intersect(area);
    }

    public void PopClip() => clip = clips.Count > 0 ? clips.Pop() : Bounds;

    public bool Visible(int x, int y) => clip.Contains(x, y);

    public void Register(Rect area, string id, int index = 0)
    {
        var target = area.Intersect(clip);
        if (!target.IsEmpty) Hotspots.Add(new Hotspot(target, id, index));
    }

    public string? HitTest(int x, int y, out int index)
    {
        for (var i = Hotspots.Count - 1; i >= 0; i--)
        {
            if (!Hotspots[i].Area.Contains(x, y))
                continue;
            index = Hotspots[i].Index;
            return Hotspots[i].Id;
        }
        index = -1;
        return null;
    }

    public void Set(int x, int y, char glyph, Rgb foreground, Rgb? background = null,
        CellStyle style = CellStyle.None, string? link = null) =>
        SetGlyph(x, y, glyph, foreground, background, style, link, Ascii);

    internal void SetTextGlyph(int x, int y, char glyph, Rgb foreground, Rgb? background,
        CellStyle style = CellStyle.None, string? link = null) =>
        SetGlyph(x, y, glyph, foreground, background, style, link, StrictAscii);

    private void SetGlyph(int x, int y, char glyph, Rgb foreground, Rgb? background,
        CellStyle style, string? link, bool ascii)
    {
        if (!clip.Contains(x, y))
            return;
        if (DisplayText.IsControl(glyph) || char.IsSurrogate(glyph) || glyph == Cell.Continuation) glyph = ' ';
        if (!ascii && glyph > '~' && DisplayText.IsWide(glyph))
        {
            SetCluster(x, y, glyph.ToString(), 2, foreground, background, style, link);
            return;
        }
        var index = y * Width + x;
        Detach(x, y);
        if (ascii && glyph > '~')
            glyph = Fold(glyph);
        Cells[index] = new Cell(glyph, foreground, background ?? Cells[index].Background, style, link);
    }

    public void SetBackground(int x, int y, Rgb background)
    {
        if (!clip.Contains(x, y))
            return;
        var index = y * Width + x;
        Cells[index] = Cells[index] with { Background = background, Style = Cells[index].Style & ~CellStyle.DefaultBackground };
    }

    // The caller will overwrite every cell in the clipped area with single-column
    // pixels. Only wide glyphs straddling a vertical edge can leave orphaned halves.
    internal void PreparePixels(Rect area)
    {
        if (Images.Count > 0) Occlude(area);
        DetachEdges(area);
    }

    private void DetachEdges(Rect area)
    {
        if (area.X == 0 && area.Right == Width) return;
        for (var y = area.Y; y < area.Bottom; y++)
        {
            if (area.X > 0 && Cells[y * Width + area.X].IsContinuation) Detach(area.X, y);
            if (area.Right < Width && Cells[y * Width + area.Right].IsContinuation) Detach(area.Right - 1, y);
        }
    }

    internal void SetPixelCell(int x, int y, char glyph, Rgb foreground, Rgb background)
    {
        Cells[y * Width + x] = new Cell(glyph, foreground, background);
    }

    public void Fill(int x, int y, int width, int height, Rgb background, char glyph = ' ', Rgb foreground = default)
    {
        // Like PreparePixels, a full run of single-column cells only needs to
        // detach the boundary pairs. Keep image occlusion explicit for Fill.
        if (width >= 8 && glyph is >= ' ' and <= '~')
        {
            var area = clip.Intersect(new(x, y, width, height));
            if (area.IsEmpty) return;
            DetachEdges(area);
            var value = new Cell(glyph, foreground, background);
            for (var row = area.Y; row < area.Bottom; row++)
                Cells.AsSpan(row * Width + area.X, area.Width).Fill(value);
            return;
        }
        for (var row = Math.Max(y, 0); row < Math.Min(y + height, Height); row++)
            for (var col = Math.Max(x, 0); col < Math.Min(x + width, Width); col++)
                Set(col, row, glyph, foreground, background);
    }

    public void Fill(Rect area, Rgb background) => Fill(area.X, area.Y, area.Width, area.Height, background);

    // Draws text and returns the number of columns used.
    public int Text(int x, int y, string text, Rgb foreground, CellStyle style = CellStyle.None,
        int maxWidth = int.MaxValue, Rgb? background = null, string? link = null)
    {
        if (string.IsNullOrEmpty(text) || maxWidth <= 0)
            return 0;
        if (TextTransform is not null) text = TextTransform(text);
        var limit = (int)Math.Min(int.MaxValue, (long)x + maxWidth);
        var start = x;
        if (DisplayText.IsSimple(text))
        {
            foreach (var ch in text)
            {
                if (x >= limit)
                    break;
                Set(x++, y, ch, foreground, background, style, link);
            }
            return x - start;
        }
        if (text.Any(DisplayText.IsControl)) text = DisplayText.Sanitize(text);
        bool strict = StrictAscii;
        var enumerator = StringInfo.GetTextElementEnumerator(text);
        while (enumerator.MoveNext())
        {
            var grapheme = enumerator.GetTextElement();
            var width = WidthPolicy is null || strict ? DisplayText.GraphemeWidth(grapheme) : Math.Clamp(WidthPolicy(grapheme), 0, 2);
            if (width == 0)
                continue;
            if (strict && (width == 2 || grapheme.Length > 1))
            {
                // Wide symbols and emoji don't survive an ASCII-only terminal.
                grapheme = "?";
                width = 1;
            }
            if ((long)x + width > limit)
                break;
            if (width == 1 && grapheme.Length == 1 && (WidthPolicy is null || strict))
                SetGlyph(x, y, grapheme[0], foreground, background, style, link, strict);
            else
                SetCluster(x, y, grapheme, width, foreground, background, style, link);
            x += width;
        }
        return x - start;
    }

    // --ascii: typographic and drawing symbols that commonly appear in text.
    private static char Fold(char ch) => ch switch
    {
        '•' or '★' or '◆' or '✦' => '*',
        '☆' or '◇' or '·' => '.',
        '│' or '┃' => '|',
        '─' or '━' or '—' or '–' => '-',
        '←' or '◀' => '<',
        '→' or '▶' => '>',
        '↑' => '^',
        '↓' => 'v',
        '“' or '”' => '"',
        '‘' or '’' => '\'',
        '…' => '.',
        '✓' => '+',
        '✗' => 'x',
        _ => ch <= '~' ? ch : '?'
    };

    public void Box(Rect area, Rgb border, Rgb? background = null, BoxStyle style = BoxStyle.Rounded)
    {
        if (MergeBorders) { JoinedBox(area, border, background, style); return; }
        if (area.Width < 2 || area.Height < 2)
            return;
        if (background is { } fill)
            Fill(area, fill);
        var (topLeft, topRight, bottomLeft, bottomRight, horizontal, vertical) = Ascii
            ? ('+', '+', '+', '+', '-', '|')
            : style switch
            {
                BoxStyle.Square => ('┌', '┐', '└', '┘', '─', '│'),
                BoxStyle.Heavy => ('┏', '┓', '┗', '┛', '━', '┃'),
                BoxStyle.Double => ('╔', '╗', '╚', '╝', '═', '║'),
                _ => ('╭', '╮', '╰', '╯', '─', '│')
            };
        for (var col = 1; col < area.Width - 1; col++)
        {
            Set(area.X + col, area.Y, horizontal, border);
            Set(area.X + col, area.Bottom - 1, horizontal, border);
        }
        for (var row = 1; row < area.Height - 1; row++)
        {
            Set(area.X, area.Y + row, vertical, border);
            Set(area.Right - 1, area.Y + row, vertical, border);
        }
        Set(area.X, area.Y, topLeft, border);
        Set(area.Right - 1, area.Y, topRight, border);
        Set(area.X, area.Bottom - 1, bottomLeft, border);
        Set(area.Right - 1, area.Bottom - 1, bottomRight, border);
    }

    public void HorizontalLine(int x, int y, int width, Rgb color, char glyph = '─')
    {
        var actual = Ascii && glyph is '─' or '━' or '═' ? '-' : glyph;
        for (var col = 0; col < width; col++)
            Set(x + col, y, actual, color);
    }

    // Darkens an area (modal backdrops, inactive panels).
    public void Dim(Rect area, double amount)
    {
        area = area.Intersect(clip);
        Occlude(area);
        for (var row = area.Y; row < area.Bottom; row++)
            for (var col = area.X; col < area.Right; col++)
            {
                var index = row * Width + col;
                var cell = Cells[index];
                Cells[index] = cell with
                {
                    Foreground = cell.Foreground.Scale(1 - amount),
                    Background = cell.Background.Scale(1 - amount * 0.6),
                    Link = null
                };
            }
    }

    public string ToPlainText()
    {
        FinishArtwork();
        if (Images.Count > 0)
        {
            var fallback = new Canvas(Width, Height) { Ascii = Ascii, AsciiDecorationsOnly = AsciiDecorationsOnly };
            fallback.Blit(this);
            return fallback.ToPlainText();
        }
        var builder = new System.Text.StringBuilder();
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var cell = this[x, y];
                if (cell.IsContinuation) continue;
                if (cell.Cluster is not null) builder.Append(DisplayText.Sanitize(cell.Cluster));
                else builder.Append(DisplayText.IsControl(cell.Glyph) ? ' ' : cell.Glyph);
            }
            builder.Append('\n');
        }
        return builder.ToString();
    }

    private void SetCluster(int x, int y, string grapheme, int width, Rgb foreground, Rgb? background,
        CellStyle style, string? link)
    {
        if (!clip.Contains(x, y) || (width == 2 && !clip.Contains(x + 1, y)))
            return;
        var index = y * Width + x;
        Detach(x, y);
        if (width == 2)
            Detach(x + 1, y);
        var single = grapheme.Length == 1;
        Cells[index] = new Cell(single ? grapheme[0] : ' ', foreground, background ?? Cells[index].Background,
            style, link, single ? null : grapheme);
        if (width == 2)
            Cells[index + 1] = new Cell(Cell.Continuation, foreground, background ?? Cells[index + 1].Background, style, link);
    }

    // Overwriting half of a wide grapheme would leave the other half dangling.
    private void Detach(int x, int y)
    {
        var index = y * Width + x;
        var cell = Cells[index];
        if (cell.IsContinuation && x > 0)
        {
            var lead = Cells[index - 1];
            Cells[index - 1] = new Cell(' ', lead.Foreground, lead.Background);
        }
        else if (x + 1 < Width && Cells[index + 1].IsContinuation)
        {
            var next = Cells[index + 1];
            Cells[index + 1] = new Cell(' ', next.Foreground, next.Background);
        }
    }

}
