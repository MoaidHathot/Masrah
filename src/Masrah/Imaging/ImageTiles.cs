namespace Masrah;

/// <summary>A reusable, cell-aligned image grid. Draw one continuous surface, then capture
/// the changed tiles. Present every frame so the writer can retain unchanged placements.</summary>
public sealed class ImageTiles
{
    private readonly (Rect Area, Rect Crop, RgbImage? Image, object? Series)[] tiles;

    /// <param name="columns">Destination width in cells.</param>
    /// <param name="rows">Destination height in cells.</param>
    /// <param name="samples">Source pixels per cell, up to the physical cell size.</param>
    /// <param name="cell">Physical cell size. Recreate the grid if it or the protocol changes.</param>
    /// <param name="protocol">Limits each tile's physical dimensions.</param>
    /// <param name="tileColumns">Maximum tile width in cells. Smaller tiles isolate local changes.</param>
    /// <param name="tileRows">Maximum tile height in cells.</param>
    public ImageTiles(int columns, int rows, CellPixels samples, CellPixels cell, ImageProtocol protocol,
        int tileColumns = int.MaxValue, int tileRows = int.MaxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tileColumns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tileRows);
        if (!cell.IsValid) throw new ArgumentOutOfRangeException(nameof(cell));
        if (!samples.IsValid || samples.Width > cell.Width || samples.Height > cell.Height)
            throw new ArgumentOutOfRangeException(nameof(samples));
        int limit = protocol == ImageProtocol.Sixel ? ImageGeometry.SixelLimit : ImageGeometry.RasterLimit;
        tileColumns = Math.Min(tileColumns, limit / cell.Width);
        tileRows = Math.Min(tileRows, limit / cell.Height);
        SurfaceColumns = checked(columns * samples.Width + 1) / 2;
        SurfaceRows = checked(rows * samples.Height + 3) / 4;
        int across = 1 + (columns - 1) / tileColumns, down = 1 + (rows - 1) / tileRows;
        tiles = new (Rect, Rect, RgbImage?, object?)[checked(across * down)];
        for (int j = 0; j < down; j++)
        for (int i = 0; i < across; i++)
        {
            int x = i * tileColumns, y = j * tileRows;
            var area = new Rect(x, y, Math.Min(tileColumns, columns - x), Math.Min(tileRows, rows - y));
            var crop = new Rect(x * samples.Width, y * samples.Height, area.Width * samples.Width, area.Height * samples.Height);
            tiles[j * across + i] = (area, crop, null, protocol == ImageProtocol.Sixel ? new object() : null);
        }
    }

    /// <summary>Dimensions to pass to Frame.Surface, including any subcell padding.</summary>
    public int SurfaceColumns { get; }
    public int SurfaceRows { get; }

    /// <summary>Capture the surface without retaining it. Returns the number of changed tiles.</summary>
    public int Capture(PixelSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (surface.Columns != SurfaceColumns || surface.Rows != SurfaceRows)
            throw new ArgumentException("Use the grid's SurfaceColumns and SurfaceRows.", nameof(surface));
        int changed = 0;
        foreach (ref var tile in tiles.AsSpan())
        {
            var next = RgbImage.Capture(surface, tile.Crop, tile.Image);
            if (next != tile.Image) changed++;
            tile.Image = next;
        }
        return changed;
    }

    /// <summary>Place the last capture at a cell origin. No recapture is necessary for a still frame.</summary>
    public void Present(Canvas canvas, int x = 0, int y = 0) => Present(canvas, x, y, null);

    internal void Present(Canvas canvas, int x, int y, Rgb? paper)
    {
        if (tiles[0].Image is null) throw new InvalidOperationException("Capture the surface before presenting it.");
        foreach (var (area, _, image, series) in tiles)
            canvas.PlaceImage(area with { X = area.X + x, Y = area.Y + y }, image!, ImageFit.FastStretch, paper, 0, series);
    }
}
