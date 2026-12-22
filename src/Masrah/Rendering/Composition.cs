namespace Masrah;

public sealed partial class Canvas
{
    public Span<Cell> Row(int y) => Cells.AsSpan(checked(y * Width), Width);
    public string ToAnsi(ColorMode colors = ColorMode.TrueColor) => new AnsiWriter(colors).Snapshot(this);

    public void Clipped(Rect area, Action<Canvas> draw)
    {
        PushClip(area);
        try { draw(this); }
        finally { PopClip(); }
    }

    public void GradientText(int x, int y, string text, Theme theme, double phase = 0, bool bold = true)
    {
        var enumerator = System.Globalization.StringInfo.GetTextElementEnumerator(text);
        var width = Math.Max(1, DisplayText.Width(text));
        var used = 0;
        while (enumerator.MoveNext())
            used += Text(x + used, y, enumerator.GetTextElement(), theme.Spectrum(phase + 0.7 * used / width),
                bold ? CellStyle.Bold : CellStyle.None);
    }

    /// <summary>Native images are an overlay. Use Occlude before covering them with text.</summary>
    public void Image(Rect area, RgbImage image, ImageFit fit = ImageFit.Contain, Rgb? matte = null, float cornerRadius = 0)
        => PlaceImage(area, image, fit, matte, cornerRadius, null);

    /// <summary>Scroll an image through the current clip at a fixed scale. Pass the full document
    /// rectangle, including offscreen rows, and the same cell geometry as the output writer.</summary>
    public void ImageWindow(Rect area, RgbImage image, CellPixels pixels, ImageFit fit = ImageFit.Contain, Rgb? matte = null,
        bool terminalBackground = false)
    {
        var visible = area.Intersect(clip);
        if (visible.IsEmpty) return;
        if (!NativeImages || Ascii || !pixels.IsValid)
        {
            var paper = matte ?? this[visible.X, visible.Y].Background;
            Occlude(visible);
            BlockImage.Draw(this, area, image, paper, fit);
            return;
        }
        var background = matte ?? this[visible.X, visible.Y].Background;
        var full = image.Resize(checked(area.Width * pixels.Width), checked(area.Height * pixels.Height), fit, background);
        var source = new Rect((visible.X - area.X) * pixels.Width, (visible.Y - area.Y) * pixels.Height,
            visible.Width * pixels.Width, visible.Height * pixels.Height);
        var slice = full.Crop(source);
        Occlude(visible);
        Fill(visible, background);
        if (terminalBackground && !slice.Rgba.IsEmpty)
            for (int y = visible.Y; y < visible.Bottom; y++)
                Row(y).Slice(visible.X, visible.Width).Fill(new(' ', default, background, CellStyle.DefaultBackground));
        Images.Add(new ImagePlacement(visible.X, visible.Y, visible.Width, visible.Height, slice, ImageFit.Stretch, background)
            { WindowSource = full, SourcePixels = source });
    }

    internal void PlaceImage(Rect area, RgbImage image, ImageFit fit, Rgb? matte, float cornerRadius, object? paletteSeries)
    {
        var visible = area.Intersect(clip);
        if (visible.IsEmpty) return;
        var paper = matte ?? this[visible.X, visible.Y].Background;
        Occlude(visible);
        if (NativeImages && !Ascii && visible == area)
        {
            Fill(area, paper);
            Images.Add(new ImagePlacement(area.X, area.Y, area.Width, area.Height, image, fit, paper, cornerRadius)
                { PaletteSeries = paletteSeries });
        }
        else BlockImage.Draw(this, area, image, paper, fit, cornerRadius);
    }

    public void Occlude(Rect area)
    {
        for (int i = SizedRuns.Count - 1; i >= 0; i--)
            if (!area.Intersect(SizedRuns[i].Bounds).IsEmpty) SizedRuns.RemoveAt(i);
        for (var i = Images.Count - 1; i >= 0; i--)
        {
            var p = Images[i];
            if (area.Intersect(p.Bounds).IsEmpty) continue;
            Images.RemoveAt(i);
            // Partial occlusion: draw a cell representation outside the occluder too.
            if (area.Intersect(p.Bounds) != p.Bounds)
            {
                var saved = clip;
                clip = Bounds;
                try { BlockImage.Draw(this, p.Bounds, p.Image, p.Matte, p.Fit, p.CornerRadius); }
                finally { clip = saved; }
            }
        }
    }

    /// <summary>Cut a cell-aligned hole in a stretched raster. Use for sparse overlays.
    /// Other fits, rounded corners and heavily fragmented layers retain Occlude's fallback.</summary>
    public void Cutout(Rect area)
    {
        area = area.Intersect(clip);
        if (area.IsEmpty) return;
        if (Images.Count > 64) { Occlude(area); return; }
        for (int i = Images.Count - 1; i >= 0; i--)
        {
            var p = Images[i]; var b = p.Bounds; var cut = b.Intersect(area);
            if (cut.IsEmpty || p.Fit is not (ImageFit.Stretch or ImageFit.FastStretch) || p.CornerRadius != 0 ||
                p.Image.Width < b.Width || p.Image.Height < b.Height) continue;
            Images.RemoveAt(i);
            Keep(new(b.X, b.Y, b.Width, cut.Y - b.Y));
            Keep(new(b.X, cut.Bottom, b.Width, b.Bottom - cut.Bottom));
            Keep(new(b.X, cut.Y, cut.X - b.X, cut.Height));
            Keep(new(cut.Right, cut.Y, b.Right - cut.Right, cut.Height));
            void Keep(Rect r)
            {
                if (r.IsEmpty) return;
                Rect Scale(int w, int h)
                {
                    int x = (r.X - b.X) * w / b.Width, y = (r.Y - b.Y) * h / b.Height;
                    return new(x, y, (r.Right - b.X) * w / b.Width - x, (r.Bottom - b.Y) * h / b.Height - y);
                }
                var crop = Scale(p.Image.Width, p.Image.Height);
                var prior = previousParts?.GetValueOrDefault(r) ?? default;
                var image = prior.Source == p.Image && prior.Crop == crop ? prior.Image : p.Image.Crop(crop);
                (parts ??= [])[r] = new(p.Image, crop, image);
                var pixels = p.SixelSize is { } size ? Scale(size.Width, size.Height) : default;
                Images.Add(p with { X = r.X, Y = r.Y, Columns = r.Width, Rows = r.Height, Image = image,
                    SixelSize = p.SixelSize.HasValue ? (pixels.Width, pixels.Height) : null,
                    PaletteSample = p.PaletteSample ?? p.Image, WindowSource = p.WindowSource,
                    SourcePixels = crop with { X = p.SourcePixels.X + crop.X, Y = p.SourcePixels.Y + crop.Y } });
            }
        }
        Occlude(area);
    }

    public void FlattenImages()
    {
        foreach (var p in Images) BlockImage.Draw(this, p.Bounds, p.Image, p.Matte, p.Fit, p.CornerRadius);
        Images.Clear();
    }

    // For off-screen layers, a default cell means transparent. An ordinary space
    // paints its background and can erase a glyph in a lower layer.
    public void ClearTransparent()
    {
        ResetArtwork();
        ScrollHint = null;
        Array.Clear(Cells);
        SizedRuns.Clear();
        Hotspots.Clear(); Images.Clear(); clips.Clear(); clip = Bounds;
    }

    public void Blit(Canvas source, int x = 0, int y = 0, double opacity = 1)
    {
        if (opacity <= 0) return;
        if (source == this) throw new ArgumentException("Use a separate source canvas.", nameof(source));
        var area = clip.Intersect(new Rect(x, y, source.Width, source.Height));
        if (area.IsEmpty) return;
        for (var py = area.Y; py < area.Bottom; py++)
        for (var px = area.X; px < area.Right; px++)
        {
            var cell = source[px - x, py - y];
            if (cell.Glyph == '\0' || cell.IsContinuation) continue;
            if (Images.Count != 0) Occlude(new(px, py, 1, 1));
            if (opacity < 1)
            {
                var under = this[px, py];
                cell = cell with { Background = Rgb.Lerp(under.Background, cell.Background, opacity),
                    Foreground = Rgb.Lerp(under.Foreground, cell.Foreground, opacity) };
            }
            var wide = px - x + 1 < source.Width && source[px - x + 1, py - y].IsContinuation;
            if (StrictAscii && (cell.Cluster is not null || wide))
                Set(px, py, '?', cell.Foreground, cell.Background, cell.Style, cell.Link);
            else if (cell.Cluster is not null || wide)
                SetCluster(px, py, cell.Cluster ?? cell.Glyph.ToString(), wide ? 2 : 1, cell.Foreground, cell.Background, cell.Style, cell.Link);
            else SetTextGlyph(px, py, cell.Glyph, cell.Foreground, cell.Background, cell.Style, cell.Link);
        }
        foreach (var p in source.Images)
        {
            var bounds = new Rect(p.X + x, p.Y + y, p.Columns, p.Rows);
            if (NativeImages && !Ascii && bounds.Intersect(clip) == bounds)
            {
                Occlude(bounds);
                Images.Add(p with { X = bounds.X, Y = bounds.Y });
            }
            else Image(bounds, p.Image, p.Fit, p.Matte, p.CornerRadius);
        }
        foreach (var h in source.Hotspots)
            Register(h.Area with { X = h.Area.X + x, Y = h.Area.Y + y }, h.Id, h.Index);
    }
}
