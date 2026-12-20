namespace Masrah;

/// <summary>Budget for live terminal buffers. Reserve the last column to avoid auto-wrap.</summary>
public sealed class Viewport
{
    public static Viewport Default { get; } = new(400 * 160, 400, 160);

    private readonly int columns, rows, cells;

    public Viewport(int maxCells, int maxColumns = int.MaxValue, int maxRows = int.MaxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCells);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxColumns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRows);
        cells = maxCells;
        columns = Math.Min(maxCells, maxColumns);
        rows = maxRows;
    }

    public (int Width, int Height) Measure(int physicalColumns, int physicalRows)
    {
        int width = Math.Min(columns, Math.Max(2, physicalColumns) - 1);
        return (width, Math.Clamp(physicalRows, 1, Math.Min(rows, cells / width)));
    }
}
