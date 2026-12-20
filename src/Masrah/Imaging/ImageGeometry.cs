namespace Masrah;

/// <summary>Cell sampling and encoder bounds for image placement.</summary>
public static class ImageGeometry
{
    public const int SixelLimit = 2048;
    public const int RasterLimit = 4096;

    /// <summary>Center an aspect-fitted image. A null protocol selects 2×4 block sampling.</summary>
    public static Rect Fit(Rect bounds, int width, int height, ImageProtocol? protocol = null, CellPixels pixels = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (protocol is null) pixels = new(2, 4);
        if (!pixels.IsValid) throw new ArgumentOutOfRangeException(nameof(pixels));
        int limit = protocol == ImageProtocol.Sixel ? SixelLimit : RasterLimit;
        int columns = Math.Min(bounds.Width, limit / pixels.Width);
        int rows = Math.Min(bounds.Height, limit / pixels.Height);
        if (columns <= 0 || rows <= 0) return new(bounds.X, bounds.Y, 0, 0);
        double aspect = (double)width / height * pixels.Height / pixels.Width;
        int w = (int)Math.Clamp(Math.Round(rows * aspect), 1, columns);
        int h = (int)Math.Clamp(Math.Round(w / aspect), 1, rows);
        return new(bounds.X + (bounds.Width - w) / 2, bounds.Y + (bounds.Height - h) / 2, w, h);
    }
}
