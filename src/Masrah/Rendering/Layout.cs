namespace Masrah;

/// <summary>Fixed dimensions are resolved first. Remaining cells are apportioned by weight.</summary>
public readonly record struct Track
{
    internal int Cells { get; }
    internal int Weight { get; }
    private Track(int cells, int weight) => (Cells, Weight) = (cells, weight);
    public static Track Fixed(int cells) => new(Math.Max(0, cells), 0);
    public static Track Fill(int weight = 1) => new(0, Math.Max(1, weight));
    public static implicit operator Track(int cells) => Fixed(cells);
}

/// <summary>Zero-based terminal-cell coordinates. Right and Bottom are exclusive.</summary>
public readonly partial record struct Rect
{
    public Rect Center(int width, int height)
    {
        var w = Math.Clamp(width, 0, Math.Max(0, Width));
        var h = Math.Clamp(height, 0, Math.Max(0, Height));
        return new(X + (Width - w) / 2, Y + (Height - h) / 2, w, h);
    }

    public Rect Row(int index, int count = 1) => Intersect(new(X, Y + index, Width, count));
    public Rect Below(int rows) => Row(rows, Height - rows);

    public (Rect Left, Rect Right) SplitLeft(int columns, int gap = 0)
    {
        columns = Math.Clamp(columns, 0, Math.Max(0, Width));
        var offset = Math.Min(Width, columns + Math.Max(0, gap));
        return (this with { Width = columns }, new(X + offset, Y, Width - offset, Height));
    }

    public Rect[] Columns(params ReadOnlySpan<Track> tracks) => Partition(tracks, horizontal: true);
    public Rect[] Rows(params ReadOnlySpan<Track> tracks) => Partition(tracks, horizontal: false);

    private Rect[] Partition(ReadOnlySpan<Track> tracks, bool horizontal)
    {
        var result = new Rect[tracks.Length];
        Split(tracks, result, horizontal);
        return result;
    }

    public void Split(ReadOnlySpan<Track> tracks, Span<Rect> output, bool horizontal, int gap = 0)
    {
        if (output.Length < tracks.Length) throw new ArgumentException("Provide a rectangle per track.", nameof(output));
        var length = Math.Max(0, horizontal ? Width : Height);
        // A gap must never consume the last available cells of a compact panel.
        gap = Math.Clamp(gap, 0, Math.Max(0, length - tracks.Length) / Math.Max(1, tracks.Length - 1));
        var space = length - Math.Max(0, tracks.Length - 1) * gap;
        long fixedTotal = 0, weight = 0;
        foreach (var t in tracks) { fixedTotal += t.Cells; weight += t.Weight; }
        var flexible = Math.Max(0, space - fixedTotal);
        var cursor = 0;
        for (var i = 0; i < tracks.Length; i++)
        {
            var t = tracks[i];
            var size = t.Weight == 0 ? Math.Min(space, t.Cells) : (int)(flexible * t.Weight / weight);
            weight -= t.Weight;
            if (t.Weight != 0) flexible -= size;
            output[i] = horizontal ? new(X + cursor, Y, size, Height) : new(X, Y + cursor, Width, size);
            space -= size;
            cursor += size + gap;
        }
    }
}
