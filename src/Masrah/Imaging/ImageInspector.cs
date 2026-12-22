namespace Masrah;

/// <summary>Use a monotonic clock. Unfocused content can suspend animation; backpressure
/// lowers the sampling budget but never changes layout or hit coordinates.</summary>
public sealed class InteractionQuality
{
    private double refineAt = double.NegativeInfinity;
    public TimeSpan Settle { get; init; } = TimeSpan.FromMilliseconds(120);
    public int PreviewPixels { get; init; } = 320_000;
    public int FullPixels { get; init; } = 8_388_608;
    public bool Active { get; set; } = true;
    public void Changed(double now) => refineAt = now + Settle.TotalSeconds;
    public bool Preview(double now) => Active && now < refineAt;
    public TimeSpan? RefineAfter(double now) => Preview(now) ? TimeSpan.FromSeconds(refineAt - now) : null;
    public int Budget(double now, FrameTiming? timing = null) => Preview(now)
        ? Math.Max(1, PreviewPixels / (timing?.Write.TotalMilliseconds > 32 ? 2 : 1)) : FullPixels;
}

/// <summary>Draw one image through a camera. The retained raster is bounded by the visible
/// window, including at high zoom. Each tile samples the same continuous transform.</summary>
public sealed class ImageInspector
{
    private readonly record struct Key(long Id, ImageViewport View, Rect Clip, TerminalGeometry Pitch,
        ImageProtocol? Protocol, Rgb Paper, int Budget, bool Preview);
    private readonly List<ImagePlacement> tiles = [];
    private Key last;
    private bool changed;
    private RgbImage? paletteSample;
    private readonly List<(double U, double V, string Id, string Label)> annotations = [];
    public event Action<string>? AnnotationClicked;
    public void Annotate(double u, double v, string id, string label)
    {
        if (!(u >= 0 && u <= 1 && v >= 0 && v <= 1)) throw new ArgumentOutOfRangeException(nameof(u));
        annotations.Add((u, v, id, DisplayText.Sanitize(label)));
    }
    public void ClearAnnotations() => annotations.Clear();
    public ViewportController Camera { get; } = new();
    public InteractionQuality Quality { get; } = new();
    public int SampleCount { get; private set; }
    public bool Handle(InputEvent e)
    {
        if (e is MouseInput { Kind: MouseKind.Press, Button: 0 } click && Camera.View.Area.Contains(click.X, click.Y))
            foreach (var a in annotations)
            {
                var (x, y) = Camera.View.ToScreen(a.U, a.V);
                if (click.Y == (int)Math.Floor(y) && click.X >= Math.Floor(x) && click.X < Math.Floor(x) + DisplayText.Width(a.Label))
                { AnnotationClicked?.Invoke(a.Id); return true; }
            }
        bool handled = Camera.Handle(e);
        changed |= handled && e is MouseInput;
        return handled;
    }
    public void Reset(ViewScale mode = ViewScale.Fit) { Camera.Reset(mode); changed = false; tiles.Clear(); last = default; paletteSample = null; }
    public void Draw(Frame frame, Rect area, RgbImage image, Rgb? background = null)
    {
        if (area.IsEmpty) return;
        double now = frame.Elapsed.TotalSeconds;
        if (changed) { Quality.Changed(now); changed = false; }
        if (Camera.Moving)
        {
            Camera.Advance(frame.Delta.TotalSeconds, frame.ReducedMotion || frame.Paused || frame.Snapshot || !Quality.Active);
            Quality.Changed(now);
            if (Camera.Moving) frame.RequestNextFrame("Image camera");
        }
        if (Quality.RefineAfter(now) is { } delay) frame.RedrawAfter(delay);
        var protocol = frame.Canvas.NativeImages ? frame.NativeProtocol ?? ImageProtocol.Sixel : (ImageProtocol?)null;
        Draw(frame.Canvas, area, image, protocol, frame.Geometry, background ?? frame.Theme.Background, now, frame.PreviousTiming);
    }
    public void Draw(Canvas canvas, Rect area, RgbImage image, ImageProtocol? protocol, TerminalGeometry pitch,
        Rgb paper, double now, FrameTiming? timing = null)
    {
        if (area.IsEmpty) return;
        if (!canvas.NativeImages || canvas.Ascii) protocol = null;
        if (protocol == null) pitch = TerminalGeometry.Blocks;
        if (changed) { Quality.Changed(now); changed = false; }
        Camera.Configure(area, pitch, image.Width, image.Height);
        var view = Camera.View;
        var visible = view.Visible.Intersect(canvas.Clip);
        if (visible.IsEmpty) return;
        var key = new Key(image.Id, view, visible, pitch, protocol, paper, Quality.Budget(now, timing), Quality.Preview(now));
        if (key != last)
        {
            tiles.Clear(); SampleCount = 0;
            var (cols, rows) = protocol.HasValue ? pitch.TileSize(protocol.Value) : (2048, 1024);
            if (image.Id != last.Id) paletteSample = null;
            if (protocol == ImageProtocol.Sixel && (visible.Width > cols || visible.Height > rows))
                paletteSample ??= image.Width <= 512 && image.Height <= 512 ? image : image.Resize(512, 512, ImageFit.FastStretch);
            var pixels = pitch.PixelBounds(visible);
            double k = Math.Min(1, Math.Sqrt(key.Budget / ((double)pixels.Width * pixels.Height)));
            for (int y = visible.Y; y < visible.Bottom; y += rows)
            for (int x = visible.X; x < visible.Right; x += cols)
            {
                var slot = new Rect(x, y, Math.Min(visible.Right - x, cols), Math.Min(visible.Bottom - y, rows));
                var physical = pitch.PixelBounds(slot);
                int w = Math.Max(1, (int)(physical.Width * k)), h = Math.Max(1, (int)(physical.Height * k));
                var tile = image.Window(view, slot, w, h, paper, key.Preview);
                SampleCount += w * h;
                tiles.Add(new ImagePlacement(x, y, slot.Width, slot.Height, tile, ImageFit.FastStretch, paper)
                    { SixelSize = (physical.Width, physical.Height), PaletteSample = protocol == ImageProtocol.Sixel ? paletteSample : null });
            }
            last = key;
        }
        canvas.Occlude(visible);
        if (protocol != null) canvas.Images.AddRange(tiles);
        else foreach (var tile in tiles) BlockImage.Draw(canvas, tile.Bounds, tile.Image, paper, ImageFit.Stretch);
        foreach (var a in annotations)
        {
            var (x, y) = view.ToScreen(a.U, a.V);
            var label = new Rect((int)Math.Floor(x), (int)Math.Floor(y), DisplayText.Width(a.Label), 1);
            if (label.Intersect(visible) != label || label.IsEmpty) continue;
            canvas.Cutout(label);
            canvas.Text(label.X, label.Y, a.Label, Rgb.White, CellStyle.Bold, label.Width, Rgb.Black);
        }
    }
}
