namespace Masrah;

/// <summary>A persistent, independently invalidated art widget. Damage and paint rectangles are local terminal cells.
/// Keep interactive controls outside the cache so focus and hit testing run on every draw.</summary>
public sealed class CachedArtwork(int width, int height, Action<PixelSurface, Rect> paint) : IWidget
{
    private PixelSurface? surface;
    private Canvas? cells;
    private Rect dirty;
    private bool all = true;
    private Theme? previous;
    private PixelMode previousMode;
    public int Width { get; } = width;
    public int Height { get; } = height;
    public PixelMode Mode { get; set; }
    public void Invalidate() => all = true;
    public void Invalidate(Rect region)
    {
        if (cells == null || all) return;
        region = cells.Bounds.Intersect(region);
        if (region.IsEmpty) return;
        if (dirty.IsEmpty) { dirty = region; return; }
        var x = Math.Min(dirty.X, region.X);
        var y = Math.Min(dirty.Y, region.Y);
        dirty = new Rect(x, y, Math.Max(dirty.Right, region.Right) - x, Math.Max(dirty.Bottom, region.Bottom) - y);
    }
    public void Draw(Frame frame, Rect area)
    {
        if (area.IsEmpty) return;
        if (cells == null || cells.Width != area.Width || cells.Height != area.Height)
        {
            surface = new PixelSurface(area.Width, area.Height);
            cells = new Canvas(area.Width, area.Height);
            all = true;
        }
        if (all || previous != frame.Theme || cells.Ascii != frame.Canvas.Ascii || cells.Monochrome != frame.Canvas.Monochrome || Mode != previousMode)
        {
            cells.Ascii = frame.Canvas.Ascii;
            cells.Monochrome = frame.Canvas.Monochrome;
            surface!.Clear(frame.Theme.Background.ToVector());
            previous = frame.Theme;
            previousMode = Mode;
            dirty = cells.Bounds;
            all = false;
        }
        if (!dirty.IsEmpty)
        {
            var damage = dirty;
            dirty = default;
            cells.PushClip(damage);
            try
            {
                paint(surface!, damage);
                surface!.Present(cells, 0, 0, frame.Theme.Background, Mode);
            }
            catch { all = true; throw; }
            finally { cells.PopClip(); }
        }
        var target = frame.Canvas;
        var visible = target.Clip.Intersect(area);
        if (visible.IsEmpty) return;
        target.PreparePixels(visible);
        if (visible == target.Bounds && visible == area) cells.Cells.CopyTo(target.Cells, 0);
        else for (var row = visible.Y; row < visible.Bottom; row++)
            cells.Row(row - area.Y).Slice(visible.X - area.X, visible.Width).CopyTo(target.Row(row)[visible.X..]);
    }
}
