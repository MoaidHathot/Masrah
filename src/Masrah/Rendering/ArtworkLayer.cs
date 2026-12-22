using System.Numerics;

namespace Masrah;

/// <summary>One reusable drawing region. Hosts with their own loop keep one per region;
/// Stage applications borrow layers in drawing order from Frame.Artwork.</summary>
public sealed class ArtworkLayer
{
    private Canvas target = null!;
    private PixelSurface? buffer;
    private ImageTiles? grid;
    private (int Width, int Height, CellPixels Samples, CellPixels Cell, ImageProtocol Protocol, bool Split) layout;
    private Rect area;
    private Rgb paper;
    private PixelMode mode;
    private bool cleared;

    public Quality Level { get; private set; }
    public bool Native => grid != null;
    public CellPixels Samples { get; private set; }
    public int Columns => grid?.SurfaceColumns ?? area.Width;
    public int Rows => grid?.SurfaceRows ?? area.Height;
    public float Scale => Math.Min(Samples.Width / 2f, Samples.Height / 4f);
    public Vector2 PixelScale => new(Samples.Width / 2f, Samples.Height / 4f);
    /// <summary>Convert a cell in the destination canvas to its center in source pixels.</summary>
    public Vector2 ToPixel(float x, float y) => new((x - area.X + .5f) * Samples.Width, (y - area.Y + .5f) * Samples.Height);

    /// <summary>Borrow a cleared drawing surface for this frame. Alternatively pass a matching surface to Present.</summary>
    public PixelSurface Surface
    {
        get
        {
            if (buffer is null || buffer.Columns != Columns || buffer.Rows != Rows) buffer = new(Columns, Rows);
            if (!cleared) buffer.Clear(paper.ToVector());
            cleared = true;
            return buffer;
        }
    }

    public ArtworkLayer Begin(Canvas canvas, Rect bounds, ArtworkQuality quality, Rgb background = default,
        Quality? level = null, PixelMode fallback = PixelMode.Quadrants, bool still = false)
    {
        if (level is < Quality.Auto or > Quality.Native) throw new ArgumentOutOfRangeException(nameof(level));
        target = canvas;
        area = bounds;
        paper = background;
        mode = fallback;
        cleared = false;
        Level = quality.Resolve(area, level, canvas.NativeImages && !canvas.Ascii && !canvas.Monochrome &&
            area.Intersect(canvas.Clip) == area, still);
        Samples = quality.Density(Level);
        if (Level == Quality.Cells) grid = null;
        else
        {
            // Dense Sixel animation costs more with many independent palettes.
            // Raster transports can skip smaller stationary patches cheaply.
            long count = (long)area.Width * area.Height * Samples.Width * Samples.Height;
            bool split = quality.Moving && quality.Protocol != ImageProtocol.Sixel && count >= 250_000;
            var next = (area.Width, area.Height, Samples, quality.Cell, quality.Protocol, split);
            if (grid is null || layout != next)
            {
                layout = next;
                grid = new(area.Width, area.Height, Samples, quality.Cell, quality.Protocol,
                    split ? (area.Width + 7) / 8 : area.Width, split ? (area.Height + 7) / 8 : area.Height);
                captured = false;
            }
        }
        return this;
    }

    private bool captured;

    /// <summary>Present the last native capture without invoking the painter. Returns false on first use,
    /// after geometry changes or if the character path needs painting.</summary>
    public bool TryReuse()
    {
        if (grid is null || !captured) return false;
        Place();
        return true;
    }

    public void Present(PixelSurface? picture = null)
    {
        if (area.IsEmpty) return;
        picture ??= Surface;
        if (picture.Columns != Columns || picture.Rows != Rows) throw new ArgumentException("Unexpected artwork dimensions.", nameof(picture));
        if (grid is null) picture.Present(target, area.X, area.Y, paper, mode);
        else
        {
            grid.Capture(picture);
            captured = true;
            Place();
        }
    }

    private void Place()
    {
        target.Occlude(area);
        int first = target.Images.Count;
        grid!.Present(target, area.X, area.Y, paper);
        target.TrackArtwork(first);
    }
}

public sealed partial class Stage
{
    private ArtworkQuality? quality;
    internal bool AdaptiveArtwork => quality != null;
    /// <summary>Shared preferences survive scene changes. Reading this property does not opt existing applications in.</summary>
    public ArtworkQuality Quality => quality ?? (disabledQuality ??= new(new ArtworkOptions { Level = Masrah.Quality.Cells }));
    private ArtworkQuality? disabledQuality;

    public Stage WithAdaptiveQuality(Action<ArtworkOptions>? configure = null)
    {
        var options = new ArtworkOptions();
        configure?.Invoke(options);
        quality = new(options, Invalidate);
        if (options.TargetFps is int fps) WithFrameRate(fps);
        Invalidate();
        return this;
    }
}

public sealed partial class Frame
{
    private readonly List<ArtworkLayer> artwork = [];
    private int nextArtwork;
    private bool wasAnimating;
    public ArtworkQuality Quality => stage.Quality;

    private void BeginArtwork()
    {
        nextArtwork = 0;
        bool enabled = stage.AdaptiveArtwork && Canvas.NativeImages && Capabilities.Colors != ColorMode.None &&
            stage.Display.Image != "blocks" && !Diagnostics.XRay && !Diagnostics.ShowStats && !Diagnostics.Inspecting;
        Quality.BeginFrame(Bounds, CellSize, enabled ? NativeProtocol ?? ImageProtocol.Sixel : null,
            Elapsed, wasAnimating ? PreviousTiming : null, stage.Display.Fps, Paused, Capabilities.Interactive);
    }

    internal void FinishArtwork()
    {
        wasAnimating = stage.Animating;
        if (artwork.Count > nextArtwork) artwork.RemoveRange(nextArtwork, artwork.Count - nextArtwork);
        Canvas.FinishArtwork();
    }

    /// <summary>Borrow a drawing layer for this cell rectangle. Call Present before drawing overlays.</summary>
    public ArtworkLayer Artwork(Rect area, Rgb? paper = null, Quality? level = null, PixelMode fallback = PixelMode.Quadrants,
        bool still = false)
    {
        if (nextArtwork == artwork.Count) artwork.Add(new());
        return artwork[nextArtwork++].Begin(Canvas, area, Quality, paper ?? Theme.Background, level, fallback, still);
    }

    /// <summary>Draw artwork at the selected density. Level overrides apply only to this region.</summary>
    public void Artwork(Rect area, Action<PixelSurface> draw, Rgb? paper = null, Quality? level = null,
        PixelMode fallback = PixelMode.Quadrants, bool still = false)
    {
        if (area.IsEmpty) return;
        var layer = Artwork(area, paper, level, fallback, still);
        draw(layer.Surface);
        layer.Present();
    }
}
