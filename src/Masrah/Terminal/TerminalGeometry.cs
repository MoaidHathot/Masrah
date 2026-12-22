namespace Masrah;

/// <summary>Edge-based mapping. Adjacent cells and tiles always share the same pixel edge.</summary>
public readonly record struct TerminalGeometry
{
    public double Width { get; }
    public double Height { get; }
    public double Aspect => Height / Width;
    public TerminalGeometry(double width, double height)
    {
        if (width is not (>= 1 and <= 64) || height is not (>= 1 and <= 128))
            throw new ArgumentOutOfRangeException(nameof(width), "Invalid physical cell pitch.");
        (Width, Height) = (width, height);
    }
    public static TerminalGeometry Blocks => new(2, 4);
    public static TerminalGeometry Resolve(int columns, int rows, CellPixels reported, (int Width, int Height)? window)
    {
        if (!reported.IsValid) throw new ArgumentOutOfRangeException(nameof(reported));
        if (window is not { } pixels || columns <= 0 || rows <= 0) return new(reported.Width, reported.Height);
        double w = (double)pixels.Width / columns, h = (double)pixels.Height / rows;
        // A stale window-size reply (or a drawable grid clipped by policy) must not
        // override a direct cell report. Allow for rounding of each whole window.
        return new(w is >= 1 and <= 64 && Math.Abs(w - reported.Width) <= .5 + .5 / columns ? w : reported.Width,
            h is >= 1 and <= 128 && Math.Abs(h - reported.Height) <= .5 + .5 / rows ? h : reported.Height);
    }
    public (double X, double Y) CellToPixel(double x, double y) => (x * Width, y * Height);
    public (double X, double Y) PixelToCell(double x, double y) => (x / Width, y / Height);
    public Rect PixelBounds(Rect cells)
    {
        int x = checked((int)Math.Floor(cells.X * Width)), y = checked((int)Math.Floor(cells.Y * Height));
        return new(x, y, checked((int)Math.Floor(cells.Right * Width) - x), checked((int)Math.Floor(cells.Bottom * Height) - y));
    }

    /// <summary>Cell-aligned, encoder-safe tile sizes. The last tile can be smaller.</summary>
    public (int Columns, int Rows) TileSize(ImageProtocol protocol)
    {
        int limit = protocol == ImageProtocol.Sixel ? ImageGeometry.SixelLimit : ImageGeometry.RasterLimit;
        return ((int)(limit / Width), (int)(limit / Height));
    }
}
