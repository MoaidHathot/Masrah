using System.Text;

namespace Masrah;

public readonly record struct RenderStats(int TotalCells, int ChangedCells, int BytesWritten, int ImagesSent);
public readonly record struct TransportStats(int Reused, int Moved, int GraphicsBytes, int ControlAndTextBytes, int ScrolledRows);

// Writes only the cells that changed since the previous frame. Native images are
// composited after the text diff; their cells are never rewritten while they stay
// on screen, because a text write would erase the image pixels underneath.
public sealed class AnsiWriter(ColorMode colors = ColorMode.TrueColor, bool hyperlinks = false, bool synchronizedUpdates = false)
{
    public const string BeginFrame = "\x1b[?2026h";
    public const string EndFrame = "\x1b[?2026l";
    private const byte Protected = 1, Repaint = 2;
    private readonly Utf8Buffer builder = new(16_384);
    internal SixelCache<byte[]> Sixels { get; set; } = new(static bytes => bytes.ToArray());
    private Cell[] previous = [];
    private byte[] mask = [];
    private int previousWidth;
    private bool hasStyle;
    private CellStyle style;
    private Rgb ink, paper;
    private string? link;
    private readonly List<ImagePlacement> previousImages = [];
    private HashSet<ImagePlacement>? oldSet, newSet;
    private const int IndexThreshold = 48;
    /// <summary>Opt in only when the application owns the full terminal width and scrolling margins.</summary>
    public bool AllowScrollRegions { get; set; }
    public TransportStats Transport { get; private set; }
    private readonly List<SizedRun> previousTitles = [];
    private bool[] stable = [];
    private bool[] damage = [];
    public ReadOnlySpan<bool> Damage => damage;
    public RenderStats Stats { get; private set; }
    public int CachedSixels => Sixels.Count;
    public int CachedSixelBytes => Sixels.Retained;
    public bool SynchronizedUpdates { get; set; } = synchronizedUpdates;
    /// <summary>Wrap graphics for a multiplexer with allow-passthrough enabled.</summary>
    public bool TmuxPassthrough { get; set; }
    private CellPixels previousImagePixels;
    private bool? previousSixelMode;

    public CellPixels ImagePixels { get; set; } = new(10, 20);
    public ImageProtocol Protocol { get; set; }
    private ImageProtocol previousProtocol;
    private Dictionary<ImagePlacement, int>? kittyIds;
    private Dictionary<ImagePlacement, int>? nextKitty;
    private int[] candidates = [];
    private int nextId;
    public bool? SixelDisplayMode { get; set; }
    public bool EmittedNativeImage { get; private set; }
    public string RestoreSixelMode => SixelDisplayMode switch
    {
        true => "\x1b[?80h",
        false => "\x1b[?80l",
        _ => "\x1b[?80r"
    };

    // Forces a complete repaint on the next frame (after a modal closes, for example).
    public void Invalidate() => previousWidth = -1;

    // Keep the previous placements and Kitty IDs until RenderUtf8 can retire them.
    internal void Configure(TerminalCapabilities capabilities, ImageProtocol protocol)
    {
        colors = capabilities.Colors;
        hyperlinks = capabilities.Hyperlinks;
        SynchronizedUpdates = capabilities.SynchronizedUpdates;
        Protocol = protocol;
        Invalidate();
    }

    // Seed a diagnostic diff without re-encoding the prior frame. The target
    // owns its mutable history; only immutable image packets can be shared.
    internal void Remember(AnsiWriter source) => Remember(source.previous, source.previousWidth,
        source.previousImages, source.previousImagePixels, source.previousSixelMode);

    internal void Remember(Canvas canvas) => Remember(canvas.Cells, canvas.Width, canvas.Images, ImagePixels, SixelDisplayMode);

    private void Remember(Cell[] cells, int width, List<ImagePlacement> images, CellPixels pixels, bool? mode)
    {
        if (previous.Length != cells.Length) previous = new Cell[cells.Length];
        cells.CopyTo(previous, 0);
        previousWidth = width;
        previousImages.Clear();
        previousImages.AddRange(images);
        previousImagePixels = pixels;
        previousSixelMode = mode;
    }

    public string Render(Canvas canvas) => Encoding.UTF8.GetString(RenderUtf8(canvas));
    /// <summary>Borrowed until the next encode. Await the write before rendering another frame.</summary>
    public ReadOnlyMemory<byte> RenderMemory(Canvas canvas)
    {
        RenderUtf8(canvas);
        return builder.WrittenMemory;
    }

    // The generated record operator passes two entire cells by value. Compare in place
    // on the hot path, checking the glyph before styles or variable-length clusters.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Differs(in Cell a, in Cell b) => a.Glyph != b.Glyph || a.Style != b.Style ||
        a.Foreground != b.Foreground || a.Background != b.Background || a.Cluster != b.Cluster || a.Link != b.Link;

    /// <summary>UTF-8 diff, valid until the next operation on this writer. One writer per output.</summary>
    public ReadOnlySpan<byte> RenderUtf8(Canvas canvas)
    {
        canvas.FinishArtwork();
        if (canvas.Images.Count != 0 && !ImagePixels.IsValid) throw new InvalidOperationException("Invalid terminal cell size.");
        builder.Clear();
        hasStyle = false;
        link = null;
        var cells = canvas.Cells;
        var resized = previous.Length != cells.Length || previousWidth != canvas.Width;
        var everyImageChanged = resized || ImagePixels != previousImagePixels || SixelDisplayMode != previousSixelMode || Protocol != previousProtocol;
        var hasImages = canvas.Images.Count != 0 || previousImages.Count != 0 || canvas.SizedRuns.Count != 0 || previousTitles.Count != 0;
        if (hasImages)
        {
            if (mask.Length != cells.Length) mask = new byte[cells.Length];
            else Array.Clear(mask);
        }
        if (stable.Length < canvas.Images.Count) stable = new bool[canvas.Images.Count];
        if (damage.Length != cells.Length) damage = new bool[cells.Length];
        var changedCells = 0;
        var imagesSent = 0;
        int reused = 0, moved = 0, graphics = 0, scroll = 0;
        bool indexed = false;
        bool ordered = !everyImageChanged && previousImages.Count == canvas.Images.Count;
        for (var i = 0; i < canvas.Images.Count; i++)
        {
            var image = canvas.Images[i];
            if (image.Bounds.IsEmpty || image.Bounds.Intersect(canvas.Bounds) != image.Bounds)
                throw new ArgumentException("Native images must be fully inside the viewport. Use Canvas.Image for clipped placement.");
            bool sameSlot = !everyImageChanged && i < previousImages.Count && previousImages[i] == image;
            ordered &= sameSlot;
            if (!sameSlot && !everyImageChanged && !indexed && previousImages.Count >= IndexThreshold)
            {
                (oldSet ??= []).UnionWith(previousImages);
                indexed = true;
            }
            stable[i] = sameSlot || !everyImageChanged && (indexed ? oldSet!.Contains(image) : previousImages.Contains(image));
            if (stable[i]) reused++;
        }
        oldSet?.Clear();
        bool indexedNext = !ordered && !everyImageChanged && canvas.Images.Count >= IndexThreshold;
        if (indexedNext) (newSet ??= []).UnionWith(canvas.Images);
        if (!resized)
        {
            if (!ordered) foreach (var old in previousImages)
                if (everyImageChanged || !(indexedNext ? newSet!.Contains(old) : canvas.Images.Contains(old)))
                    Mark(canvas, old.Bounds, Repaint);
            foreach (var title in previousTitles)
                if (!canvas.SizedRuns.Contains(title)) Mark(canvas, title.Bounds, Repaint);
        }
        for (var i = 0; i < canvas.Images.Count; i++)
            Mark(canvas, canvas.Images[i].Bounds, stable[i] ? Protected : Repaint);
        foreach (var title in canvas.SizedRuns)
            Mark(canvas, title.Bounds, !resized && previousTitles.Contains(title) ? Protected : Repaint);

        if (resized)
        {
            Array.Fill(damage, true);
            changedCells = cells.Length;
        }
        else if (!hasImages)
        {
            for (var i = 0; i < cells.Length; i++)
            {
                damage[i] = Differs(in cells[i], in previous[i]);
                if (damage[i]) changedCells++;
            }
        }
        else
        {
            for (var i = 0; i < cells.Length; i++)
            {
                damage[i] = mask[i] != Protected && (mask[i] == Repaint || Differs(in cells[i], in previous[i]));
                if (damage[i]) changedCells++;
            }
        }

        // Native placements have independent protection and repaint history.
        if (changedCells == 0 && !hasImages)
        {
            Transport = default;
            previousProtocol = Protocol;
            Stats = new(cells.Length, 0, 0, 0);
            return builder.Written;
        }
        if (SynchronizedUpdates) builder.Append(BeginFrame);
        if (AllowScrollRegions && !resized && !hasImages && canvas.ScrollHint is { } hint)
            scroll = TryScroll(canvas, hint.Area, hint.Lines, ref changedCells);
        if (!ordered && kittyIds is { Count: > 0 })
        {
            if (indexedNext)
            {
                nextKitty ??= [];
                if (candidates.Length < canvas.Images.Count) candidates = new int[canvas.Images.Count];
                for (int i = canvas.Images.Count - 1; i >= 0; i--)
                {
                    if (stable[i]) continue;
                    var key = KittySource(canvas.Images[i]);
                    candidates[i] = nextKitty.GetValueOrDefault(key, -1);
                    nextKitty[key] = i;
                }
            }
            foreach (var old in previousImages)
            {
                if (!everyImageChanged && (indexedNext ? newSet!.Contains(old) : canvas.Images.Contains(old))) continue;
                if (!kittyIds.Remove(old, out var imageId)) continue;
                if (!everyImageChanged && ReuseKittyPlacement(old, imageId, canvas.Images, indexedNext)) continue;
                int start = builder.Length;
                builder.Append("\x1b_Ga=d,d=I,q=2,i=").Append(imageId).Append("\x1b\\");
                if (TmuxPassthrough) builder.WrapTmux(start);
                graphics += builder.Length - start;
            }
            nextKitty?.Clear();
        }
        newSet?.Clear();
        previousProtocol = Protocol;
        if (resized) builder.Append("\x1b[0m\x1b[2J"u8);
        for (var y = 0; y < canvas.Height; y++)
        {
            var x = 0;
            while (x < canvas.Width)
            {
                var index = y * canvas.Width + x;
                if (!damage[index])
                {
                    var skip = damage.AsSpan(index, canvas.Width - x).IndexOf(true);
                    if (skip < 0) break;
                    x += skip;
                    index += skip;
                }
                // A changed continuation is redrawn through its leading cell.
                if (cells[index].IsContinuation && x > 0 && (!hasImages || mask[index - 1] != Protected))
                {
                    x--;
                    index--;
                }
                CloseLink();
                builder.Append("\x1b["u8).Append(y + 1).Append(';').Append(x + 1).Append('H');
                do
                {
                    ref readonly var cell = ref cells[index];
                    if (cell.IsContinuation)
                        WriteCell(cell with { Glyph = ' ' });
                    else
                        WriteCell(cell);
                    x++;
                    index++;
                    // The terminal already advanced over the second half of a wide grapheme.
                    if (!cell.IsContinuation && x < canvas.Width && cells[index].IsContinuation)
                    {
                        x++;
                        index++;
                    }
                } while (x < canvas.Width && damage[index]);
            }
        }
        CloseLink();
        foreach (var title in canvas.SizedRuns)
        {
            if (!resized && previousTitles.Contains(title)) continue;
            var rect = title.Bounds;
            builder.Append("\x1b["u8).Append(rect.Y + 1).Append(';').Append(rect.X + 1).Append('H');
            WriteFormat(new Cell(' ', title.Ink, title.Paper, title.Style));
            builder.Append("\x1b]66;s="u8).Append(rect.Height).Append(';').Append(title.Text).Append("\x1b\\"u8);
        }
        previousTitles.Clear();
        previousTitles.AddRange(canvas.SizedRuns);
        if (changedCells > 0) builder.Append("\x1b[0m"u8);
        for (var i = 0; i < canvas.Images.Count; i++)
        {
            if (stable[i])
                continue;
            var image = canvas.Images[i];
            int start = builder.Length;
            if (Protocol != ImageProtocol.Sixel)
            {
                var id = 0;
                bool move = Protocol == ImageProtocol.Kitty && (kittyIds ??= []).TryGetValue(image, out id);
                if (!move)
                {
                    imagesSent++;
                    if (Protocol == ImageProtocol.Kitty) kittyIds![image] = id = ++nextId;
                }
                NativeImageProtocol.Write(builder, image, ImagePixels, Protocol, id, move);
                if (TmuxPassthrough) builder.WrapTmux(start);
                if (move) moved++;
                graphics += builder.Length - start;
                continue;
            }
            imagesSent++;
            var (pixelWidth, pixelHeight) = image.SixelSize ?? (image.Columns * ImagePixels.Width, image.Rows * ImagePixels.Height);
            var encoded = Sixels.Encode(image.Image, pixelWidth, pixelHeight,
                image.Matte, Math.Min(ImagePixels.Width, ImagePixels.Height) * image.CornerRadius, image.Fit,
                canvas.PaletteSource(image), image.PaletteSeries);
            builder.Append("\u001b7");
            if (!SixelDisplayMode.HasValue) builder.Append("\x1b[?80s");
            // DECSDM reset = graphics start at the current cursor, not at page 0,0.
            builder.Append("\x1b[?80l\x1b[").Append(image.Y + 1).Append(';').Append(image.X + 1).Append('H');
            builder.Append(encoded).Append(RestoreSixelMode).Append("\u001b8");
            if (TmuxPassthrough) builder.WrapTmux(start);
            graphics += builder.Length - start;
            EmittedNativeImage = true;
        }
        Remember(canvas);
        if (changedCells == 0 && graphics == 0) builder.Clear();
        else if (SynchronizedUpdates) builder.Append(EndFrame);
        Transport = new(reused, moved, graphics, builder.Length - graphics, scroll);
        Stats = new(cells.Length, changedCells, builder.Length, imagesSent);
        return builder.Written;
    }

    private int TryScroll(Canvas canvas, Rect area, int lines, ref int changed)
    {
        int count = Math.Abs(lines), width = canvas.Width;
        int first = area.Y * width, size = area.Height * width;
        int overlap = size - count * width;
        int source = first + Math.Max(0, lines) * width, dest = first + Math.Max(0, -lines) * width;
        if (overlap < 64 || !canvas.Cells.AsSpan(dest, overlap).SequenceEqual(previous.AsSpan(source, overlap))) return 0;
        // Conservatively decline small or sparse changes. Only rewrite exposed rows.
        int prior = damage.AsSpan(first, size).Count(true);
        if (prior <= count * width + 48) return 0;
        builder.Append("\e[0m\e["u8).Append(area.Y + 1).Append(';').Append(area.Bottom).Append('r')
            .Append("\e["u8).Append(count).Append(lines > 0 ? 'S' : 'T').Append("\e[r"u8);
        damage.AsSpan(dest, overlap).Clear();
        damage.AsSpan(lines > 0 ? first + overlap : first, count * width).Fill(true);
        changed += count * width - prior;
        return lines;
    }

    private static ImagePlacement KittySource(ImagePlacement p) => p.WindowSource is { } source ? new(0, 0, 0, 0, source) : p with { X = 0, Y = 0 };
    private bool ReuseKittyPlacement(ImagePlacement old, int id, List<ImagePlacement> images, bool indexed)
    {
        if (indexed)
        {
            var key = KittySource(old);
            if (!nextKitty!.TryGetValue(key, out int index) || index < 0) return false;
            nextKitty[key] = candidates[index];
            kittyIds!.Add(images[index], id);
            return true;
        }
        foreach (var next in images)
        {
            // Each visible occurrence owns its own id. A duplicate logo must never steal the
            // placement of another occurrence that is still on screen.
            if (kittyIds!.ContainsKey(next)) continue;
            if (old.WindowSource != null ? next.WindowSource != old.WindowSource :
                next != (old with { X = next.X, Y = next.Y })) continue;
            kittyIds.Add(next, id);
            return true;
        }
        return false;
    }

    public string Snapshot(Canvas canvas)
    {
        if (colors == ColorMode.None) return canvas.ToPlainText();
        if (canvas.Images.Count > 0)
        {
            var fallback = new Canvas(canvas.Width, canvas.Height) { Ascii = canvas.Ascii, AsciiDecorationsOnly = canvas.AsciiDecorationsOnly };
            fallback.Blit(canvas);
            canvas = fallback;
        }
        builder.Clear();
        hasStyle = false;
        link = null;
        for (var y = 0; y < canvas.Height; y++)
        {
            for (var x = 0; x < canvas.Width; x++)
            {
                var cell = canvas[x, y];
                if (!cell.IsContinuation)
                    WriteCell(cell);
            }
            CloseLink();
            builder.Append("\x1b[0m\r\n");
            hasStyle = false;
        }
        return builder.ToString();
    }

    private void Mark(Canvas canvas, Rect image, byte value)
    {
        for (var row = Math.Max(0, image.Y); row < Math.Min(canvas.Height, image.Bottom); row++)
            for (var col = Math.Max(0, image.X); col < Math.Min(canvas.Width, image.Right); col++)
            {
                var index = row * canvas.Width + col;
                // A stable image wins over a repaint request from an old, overlapping placement.
                if (value == Protected || mask[index] != Protected)
                    mask[index] = value;
            }
    }

    private void WriteStyle(CellStyle next)
    {
        if (!hasStyle) builder.Append("\x1b[0m"u8);
        var changed = hasStyle ? style ^ next : (CellStyle)byte.MaxValue;
        if ((changed & (CellStyle.Bold | CellStyle.Dim)) != 0)
        {
            builder.Append("\x1b[22m"u8);
            if ((next & CellStyle.Bold) != 0) builder.Append("\x1b[1m"u8);
            if ((next & CellStyle.Dim) != 0) builder.Append("\x1b[2m"u8);
        }
        if ((changed & CellStyle.Italic) != 0)
            builder.Append((next & CellStyle.Italic) != 0 ? "\x1b[3m"u8 : "\x1b[23m"u8);
        if ((changed & CellStyle.Underline) != 0)
            builder.Append((next & CellStyle.Underline) != 0 ? "\x1b[4m"u8 : "\x1b[24m"u8);
        var delta = (hasStyle ? style : CellStyle.None) ^ next;
        if ((delta & CellStyle.Strikethrough) != 0)
            builder.Append((next & CellStyle.Strikethrough) != 0 ? "\x1b[9m"u8 : "\x1b[29m"u8);
        if (colors != ColorMode.None && (delta & CellStyle.Reverse) != 0)
            builder.Append((next & CellStyle.Reverse) != 0 ? "\x1b[7m"u8 : "\x1b[27m"u8);
        style = next;
    }

    private void WriteFormat(in Cell cell)
    {
        var previousStyle = style;
        if (!hasStyle || style != cell.Style) WriteStyle(cell.Style);
        if (!hasStyle || ink != cell.Foreground)
        {
            ink = cell.Foreground;
            WriteColor(ink, false);
        }
        if (!hasStyle || paper != cell.Background || ((previousStyle ^ style) & (CellStyle.DefaultBackground | CellStyle.Reverse)) != 0)
        {
            if (colors == ColorMode.None)
            {
                static bool Inverted(Rgb background, CellStyle flags) => (flags & CellStyle.Reverse) != 0 ^
                    ((flags & CellStyle.DefaultBackground) == 0 && background.Luminance >= .42);
                var reverse = Inverted(cell.Background, style);
                if (reverse != (hasStyle && Inverted(paper, previousStyle))) builder.Append(reverse ? "\x1b[7m"u8 : "\x1b[27m"u8);
            }
            else if ((style & CellStyle.DefaultBackground) != 0) builder.Append("\x1b[49m"u8);
            else WriteColor(cell.Background, true);
            paper = cell.Background;
        }
        hasStyle = true;
    }

    private void WriteCell(in Cell cell)
    {
        WriteFormat(cell);
        if (hyperlinks && link != cell.Link)
        {
            CloseLink();
            if (cell.Link is { Length: > 0 } target && !target.Any(DisplayText.IsControl))
            {
                builder.Append("\x1b]8;;").Append(cell.Link).Append("\x1b\\");
                link = cell.Link;
            }
        }
        if (cell.Cluster is not null)
            builder.Append(cell.Cluster.Any(DisplayText.IsControl) ? DisplayText.Sanitize(cell.Cluster) : cell.Cluster);
        else
            builder.Append(DisplayText.IsControl(cell.Glyph) ? ' ' : cell.Glyph);
    }

    private void CloseLink()
    {
        if (link is null)
            return;
        builder.Append("\x1b]8;;\x1b\\");
        link = null;
    }

    private void WriteColor(Rgb color, bool background)
    {
        if (colors != ColorMode.None) builder.AppendColor(colors, color, background);
    }

    private static readonly int[] CubeLevels = [0, 95, 135, 175, 215, 255];
    private static readonly Rgb[] LegacyPalette =
    [
        Rgb.Hex(0x000000), Rgb.Hex(0x800000), Rgb.Hex(0x008000), Rgb.Hex(0x808000),
        Rgb.Hex(0x000080), Rgb.Hex(0x800080), Rgb.Hex(0x008080), Rgb.Hex(0xC0C0C0),
        Rgb.Hex(0x808080), Rgb.Hex(0xFF0000), Rgb.Hex(0x00FF00), Rgb.Hex(0xFFFF00),
        Rgb.Hex(0x0000FF), Rgb.Hex(0xFF00FF), Rgb.Hex(0x00FFFF), Rgb.Hex(0xFFFFFF)
    ];

    public static int Palette256(Rgb color)
    {
        static int Level(byte value)
        {
            var best = 0;
            for (var i = 1; i < CubeLevels.Length; i++)
                if (Math.Abs(value - CubeLevels[i]) < Math.Abs(value - CubeLevels[best])) best = i;
            return best;
        }
        var r = Level(color.R);
        var g = Level(color.G);
        var b = Level(color.B);
        var cube = new Rgb((byte)CubeLevels[r], (byte)CubeLevels[g], (byte)CubeLevels[b]);
        var gray = Math.Clamp((int)Math.Round(((color.R + color.G + color.B) / 3.0 - 8) / 10), 0, 23);
        var grayValue = (byte)(8 + gray * 10);
        return Distance(color, new Rgb(grayValue, grayValue, grayValue)) < Distance(color, cube)
            ? 232 + gray : 16 + 36 * r + 6 * g + b;
    }

    public static int Palette16(Rgb color)
    {
        var best = 0;
        for (var i = 1; i < LegacyPalette.Length; i++)
            if (Distance(color, LegacyPalette[i]) < Distance(color, LegacyPalette[best])) best = i;
        return best;
    }

    private static int Distance(Rgb a, Rgb b) => (a.R - b.R) * (a.R - b.R)
        + (a.G - b.G) * (a.G - b.G) + (a.B - b.B) * (a.B - b.B);
}
