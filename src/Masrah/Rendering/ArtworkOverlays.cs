namespace Masrah;

public sealed partial class Canvas
{
    private List<Rect>? uncovered;
    private bool pendingArtwork;
    private readonly record struct Fragment(RgbImage Source, Rect Crop, RgbImage Image);
    private Dictionary<Rect, Fragment>? previousParts, parts;

    // All the pieces around one caption must quantize the same sky or
    // gradient consistently, rather than selecting a new palette at each edge.
    internal RgbImage? PaletteSource(ImagePlacement placement) =>
        placement.PaletteSample ?? (parts != null && parts.TryGetValue(placement.Bounds, out var part) && part.Image == placement.Image
            ? part.Source : null);

    private void ResetArtwork()
    {
        pendingArtwork = false;
        (previousParts, parts) = (parts, previousParts);
        parts?.Clear();
    }

    internal void TrackArtwork(int first)
    {
        pendingArtwork = true;
        for (int i = first; i < Images.Count; i++) Images[i] = Images[i] with { Artwork = true };
    }

    /// <summary>Leave cell text painted after artwork visible. Stage performs this after overlays.
    /// A custom loop should call this after drawing, before reading or exporting placements.</summary>
    public void FinishArtwork() => FinishArtwork(Bounds);

    /// <summary>Finalize artwork only inside the visible cell rectangle, for example before
    /// drawing an opaque side panel. This crops the original view without scaling it.</summary>
    public void FinishArtwork(Rect visible)
    {
        if (!pendingArtwork) return;
        pendingArtwork = false;
        for (int index = Images.Count - 1; index >= 0; index--)
        {
            var tile = Images[index];
            if (!tile.Artwork) continue;
            var area = tile.Bounds;
            var shown = area.Intersect(visible);
            if (shown.IsEmpty) { Images.RemoveAt(index); continue; }
            var blank = new Cell(' ', default, tile.Matte);
            var pieces = uncovered ??= [];
            pieces.Clear();
            // Join equal runs down successive rows. Native pixels cover cells,
            // so a title or crosshair needs a hole, not a second text paint.
            for (int y = shown.Y; y < shown.Bottom && pieces.Count <= 64; y++)
            {
                var row = Row(y);
                for (int x = shown.X; x < shown.Right;)
                {
                    if (row[x] != blank) { x++; continue; }
                    int start = x++;
                    while (x < shown.Right && row[x] == blank) x++;
                    int i = pieces.Count - 1;
                    while (i >= 0 && (pieces[i].Bottom != y || pieces[i].X != start || pieces[i].Right != x)) i--;
                    if (i >= 0) pieces[i] = pieces[i] with { Height = pieces[i].Height + 1 };
                    else pieces.Add(new(start, y, x - start, 1));
                }
            }
            if (pieces.Count == 1 && pieces[0] == area) continue;
            Images.RemoveAt(index);
            if (pieces.Count > 64)
            {
                // A dense field of character sprites would create hundreds of
                // packets. Composite those cells over a single block fallback.
                var fallback = new Canvas(area.Width, area.Height);
                BlockImage.Draw(fallback, fallback.Bounds, tile.Image, tile.Matte, tile.Fit);
                for (int y = shown.Y; y < shown.Bottom; y++)
                for (int x = shown.X; x < shown.Right; x++)
                    if (this[x, y] == blank) Cells[y * Width + x] = fallback[x - area.X, y - area.Y];
                continue;
            }
            int dx = tile.Image.Width / area.Width, dy = tile.Image.Height / area.Height;
            foreach (var part in pieces)
            {
                var crop = new Rect((part.X - area.X) * dx, (part.Y - area.Y) * dy, part.Width * dx, part.Height * dy);
                var prior = previousParts?.GetValueOrDefault(part) ?? default;
                var image = prior.Source == tile.Image && prior.Crop == crop ? prior.Image : tile.Image.Fragment(crop, prior.Image);
                (parts ??= [])[part] = new(tile.Image, crop, image);
                Images.Add(tile with { X = part.X, Y = part.Y, Columns = part.Width, Rows = part.Height,
                    Image = image, Artwork = false });
            }
        }
    }
}
