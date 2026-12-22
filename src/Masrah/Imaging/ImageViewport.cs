namespace Masrah;

public enum ViewScale { Fit, Fill, Original }

/// <summary>Immutable transform between source pixels and absolute fractional terminal cells.
/// Use the same snapshot for painting, annotations and hit testing. Positive pan looks right/down.</summary>
public readonly record struct ImageViewport(Rect Area, double Width, double Height, double PanX, double PanY)
{
    public double Left => Area.X + (Area.Width - Width) / 2 - PanX;
    public double Top => Area.Y + (Area.Height - Height) / 2 - PanY;
    public Rect Visible
    {
        get
        {
            int x = (int)Math.Max(Area.X, Math.Floor(Left)), y = (int)Math.Max(Area.Y, Math.Floor(Top));
            return new(x, y, (int)Math.Min(Area.Right, Math.Ceiling(Left + Width)) - x,
                (int)Math.Min(Area.Bottom, Math.Ceiling(Top + Height)) - y);
        }
    }

    public static ImageViewport Create(Rect area, TerminalGeometry pitch, int width, int height, double zoom = 1,
        double panX = 0, double panY = 0, ViewScale mode = ViewScale.Fit)
    {
        if (area.IsEmpty || pitch.Width < 1 || width <= 0 || height <= 0 || !double.IsFinite(zoom) || zoom <= 0 ||
            !double.IsFinite(panX) || !double.IsFinite(panY)) throw new ArgumentOutOfRangeException(nameof(area));
        var (w, h) = pitch.PixelToCell(width, height);
        double scale = mode switch
        {
            ViewScale.Fill => Math.Max(area.Width / w, area.Height / h),
            ViewScale.Original => 1,
            _ => Math.Min(area.Width / w, area.Height / h)
        };
        w *= scale * zoom; h *= scale * zoom;
        if (!double.IsFinite(w + h) || w <= 0 || h <= 0) throw new ArgumentOutOfRangeException(nameof(zoom));
        return new ImageViewport(area, w, h, 0, 0).PanTo(panX, panY);
    }

    public ImageViewport PanTo(double x, double y)
    {
        double dx = Math.Max(0, (Width - Area.Width) / 2), dy = Math.Max(0, (Height - Area.Height) / 2);
        return this with { PanX = Math.Clamp(x, -dx, dx), PanY = Math.Clamp(y, -dy, dy) };
    }
    public (double U, double V) ToSource(double x, double y) => ((x - Left) / Width, (y - Top) / Height);
    public (double X, double Y) ToScreen(double u, double v) => (Left + Width * u, Top + Height * v);
    public (double X, double Y) Anchor(double factor, double x, double y)
    {
        double dx = x - (Area.X + Area.Width * .5), dy = y - (Area.Y + Area.Height * .5);
        if (x < Left || y < Top || x >= Left + Width || y >= Top + Height) dx = dy = 0;
        return ((PanX + dx) * factor - dx, (PanY + dy) * factor - dy);
    }
    public (int Width, int Height) Samples(TerminalGeometry pitch, int budget, double scale = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(budget);
        if (scale is not (> 0 and <= 1)) throw new ArgumentOutOfRangeException(nameof(scale));
        var box = Visible;
        var pixels = pitch.PixelBounds(box);
        double k = Math.Min(scale, Math.Sqrt(budget / ((double)pixels.Width * pixels.Height)));
        k = Math.Min(k, 8192.0 / Math.Max(pixels.Width, pixels.Height));
        return (Math.Max(box.Width, (int)(pixels.Width * k)), Math.Max(box.Height, (int)(pixels.Height * k)));
    }
}

/// <summary>Reusable camera gesture controller. Time is supplied by the caller for deterministic replay.</summary>
public sealed class ViewportController
{
    private double x, y, velocityX, velocityY, previousTime, target = 1;
    private int width, height;
    private TerminalGeometry pitch;
    private bool dragging;
    public ViewScale Mode { get; private set; }
    public double Zoom { get; private set; } = 1;
    public double MinimumZoom { get; init; } = .25;
    public double MaximumZoom { get; init; } = 8;
    public bool Inertia { get; set; }
    public ImageViewport View { get; private set; }
    public bool Moving => target != Zoom || !dragging && Inertia && Math.Abs(velocityX) + Math.Abs(velocityY) > .1;
    public void Configure(Rect bounds, TerminalGeometry cell, int sourceWidth, int sourceHeight)
    {
        if (View.Area == bounds && pitch == cell && width == sourceWidth && height == sourceHeight) return;
        var (u, v) = width > 0 ? View.ToSource(View.Area.X + View.Area.Width * .5, View.Area.Y + View.Area.Height * .5) : (.5, .5);
        pitch = cell; width = sourceWidth; height = sourceHeight;
        var next = ImageViewport.Create(bounds, pitch, width, height, Zoom, mode: Mode);
        View = next.PanTo((u - .5) * next.Width, (v - .5) * next.Height);
    }
    public void Reset(ViewScale mode = ViewScale.Fit)
    {
        Mode = mode; target = Zoom = 1; velocityX = velocityY = 0; dragging = false;
        if (width != 0) View = ImageViewport.Create(View.Area, pitch, width, height, mode: Mode);
    }
    public void ZoomTo(double zoom, bool animate = false)
    {
        if (!double.IsFinite(zoom)) throw new ArgumentOutOfRangeException(nameof(zoom));
        target = Math.Clamp(zoom, MinimumZoom, MaximumZoom);
        if (!animate) Change(target, View.Area.X + View.Area.Width * .5, View.Area.Y + View.Area.Height * .5);
    }
    public void Pan(double columns, double rows) => View = View.PanTo(View.PanX + columns, View.PanY + rows);
    private void Change(double zoom, double col, double row)
    {
        if (width > 0)
        {
            var anchor = View.Anchor(zoom / Zoom, col, row);
            View = ImageViewport.Create(View.Area, pitch, width, height, zoom, anchor.X, anchor.Y, Mode);
        }
        Zoom = zoom;
    }
    public bool Handle(InputEvent input)
    {
        var a = View.Area;
        if (input is MouseInput m)
        {
            if (!dragging && !a.Contains(m.X, m.Y)) return false;
            if (m.WheelDelta != 0 && double.IsFinite(m.WheelDelta))
            {
                target = Math.Clamp(Zoom * Math.Pow(2, m.WheelDelta / 8), MinimumZoom, MaximumZoom);
                if (Math.Abs(target - 1) < 1e-9) target = 1;
                velocityX = velocityY = 0;
                Change(target, m.X + .5, m.Y + .5); return true;
            }
            if (m.HorizontalWheelDelta != 0) { Pan(m.HorizontalWheelDelta * 3, 0); return true; }
            if (m is { Kind: MouseKind.Press, Button: 0 }) { dragging = true; velocityX = velocityY = 0; }
            else if (dragging && m.Kind is MouseKind.Move or MouseKind.Release)
            {
                var dt = m.Timestamp - previousTime;
                if (dt > 0 && (m.X != x || m.Y != y || dt > .08))
                {
                    velocityX = (x - m.X) / Math.Max(dt, .01); velocityY = (y - m.Y) / Math.Max(dt, .01);
                }
                Pan(x - m.X, y - m.Y); dragging = m.Kind != MouseKind.Release;
            }
            else return false;
            (x, y, previousTime) = (m.X, m.Y, m.Timestamp); return true;
        }
        if (input is not KeyInput { Kind: not KeyEventKind.Release } k) return false;
        if (k.Char is '+' or '=') ZoomTo(Zoom * Math.Pow(2, .125));
        else if (k.Char == '-') ZoomTo(Zoom * Math.Pow(2, -.125));
        else if (k.Char == '0') Reset();
        else if (k.Char == '1') Reset(ViewScale.Original);
        else if (k.Key == ConsoleKey.LeftArrow) Pan(-4, 0);
        else if (k.Key == ConsoleKey.RightArrow) Pan(4, 0);
        else if (k.Key == ConsoleKey.UpArrow) Pan(0, -2);
        else if (k.Key == ConsoleKey.DownArrow) Pan(0, 2);
        else return false;
        return true;
    }
    public void Advance(double seconds, bool reducedMotion = false)
    {
        if (!Moving) return;
        if (reducedMotion) { ZoomTo(target); velocityX = velocityY = 0; return; }
        double decay = Math.Exp(-12 * Math.Max(0, seconds));
        if (Zoom != target)
        {
            double next = target + (Zoom - target) * decay;
            Change(Math.Abs(next - target) < .0001 ? target : next, View.Area.X + View.Area.Width * .5, View.Area.Y + View.Area.Height * .5);
        }
        if (!dragging && Inertia)
        {
            Pan(velocityX * (1 - decay) / 12, velocityY * (1 - decay) / 12);
            velocityX *= decay; velocityY *= decay;
        }
    }
}
