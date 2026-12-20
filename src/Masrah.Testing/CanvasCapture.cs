namespace Masrah.Testing;

/// <summary>Retain an owner-loop frame after its canvas and writer have been reused.</summary>
public sealed class CanvasCapture
{
    private readonly Cell[] cells;
    public int Width { get; }
    public int Height { get; }
    public IReadOnlyList<ImagePlacement> Images { get; }
    public IReadOnlyList<Hotspot> Hotspots { get; }
    public RenderStats Stats { get; }
    public Cell this[int x, int y] => (uint)x < Width && (uint)y < Height ? cells[y * Width + x] : throw new ArgumentOutOfRangeException();
    public CanvasCapture(Canvas canvas, AnsiWriter? writer = null)
    {
        Width = canvas.Width;
        Height = canvas.Height;
        cells = canvas.Cells.ToArray();
        Images = Array.AsReadOnly(canvas.Images.ToArray());
        Hotspots = Array.AsReadOnly(canvas.Hotspots.ToArray());
        Stats = writer?.Stats ?? default;
    }
    public IEnumerable<(int X, int Y)> Differences(CanvasCapture other)
    {
        for (int y = 0; y < Math.Max(Height, other.Height); y++)
        for (int x = 0; x < Math.Max(y < Height ? Width : 0, y < other.Height ? other.Width : 0); x++)
        {
            bool here = x < Width && y < Height, there = x < other.Width && y < other.Height;
            if (here != there || here && this[x,y] != other[x,y]) yield return (x,y);
        }
    }
    public void Validate()
    {
        var bounds = new Rect(0, 0, Width, Height);
        foreach (var spot in Hotspots)
            if (spot.Area.Intersect(bounds) != spot.Area) throw new InvalidDataException($"Hotspot {spot.Id} exceeds the canvas.");
        foreach (var image in Images)
            if (image.Bounds.Intersect(bounds) != image.Bounds) throw new InvalidDataException("Image exceeds the canvas.");
        for (int i = 0; i < cells.Length; i++)
            if (cells[i].IsContinuation && (i % Width == 0 || cells[i - 1].IsContinuation ||
                DisplayText.Width(cells[i - 1].Cluster ?? cells[i - 1].Glyph.ToString()) != 2))
                throw new InvalidDataException($"Orphan continuation at {i % Width},{i / Width}.");
    }
}
