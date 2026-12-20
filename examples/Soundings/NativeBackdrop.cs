using System.Numerics;

namespace Masrah.Examples;

public sealed partial class Soundings
{
    // Three RGB float planes (scene, land, light) plus the immutable presentation.
    // Bound the whole composition, not just the individual transport packets.
    private const int MaxPixels = 2048 * 2048;
    private const int SixelPixelsPerSecond = 20_000_000, RasterPixelsPerSecond = 4_000_000;
    private NativeBackdrop? backdrop;
    internal Func<bool>? Covered { get; set; }

    private readonly record struct Exposure(int Columns, int Rows, CellPixels Cell, ImageProtocol Protocol,
        Shot Camera, double MoveStart, bool Dark, bool Rain, Vector2 Ping, double PingStart, bool Held, double Sample);

    private sealed class NativeBackdrop(Exposure exposure, PixelSurface surface)
    {
        public Exposure Exposure { get; } = exposure;
        private readonly List<(Rect Area, RgbImage Image)> tiles = Capture(exposure, surface);

        // A wide window can exceed one Sixel's 2048-pixel limit. Render once
        // across the entire bay, then cut only at cell boundaries (no scaling).
        private static List<(Rect, RgbImage)> Capture(Exposure view, PixelSurface surface)
        {
            int limit = view.Protocol == ImageProtocol.Sixel ? ImageGeometry.SixelLimit : ImageGeometry.RasterLimit;
            int dx = view.Cell.Width, dy = view.Cell.Height;
            int columns = limit / dx, rows = limit / dy;
            List<(Rect, RgbImage)> result = [];
            for (int y = 0; y < view.Rows; y += rows)
            for (int x = 0; x < view.Columns; x += columns)
            {
                var slot = new Rect(x, y, Math.Min(columns, view.Columns - x), Math.Min(rows, view.Rows - y));
                var crop = new Rect(x * dx, y * dy, slot.Width * dx, slot.Height * dy);
                result.Add((slot, RgbImage.FromSurface(surface, crop)));
            }
            return result;
        }

        public void Present(Frame f)
        {
            foreach (var (area, image) in tiles) f.Image(area, image, ImageFit.Stretch);
        }
    }

    private bool DrawNative(Frame f, int columns, int rows, double seconds, bool dark, bool showers)
    {
        if (!WantsNative || !f.Canvas.NativeImages || f.CellSize is not { IsValid: true } cell ||
            f.Capabilities.Colors == ColorMode.None || Stage.Display.Image == "blocks" ||
            guide.Open || helm.IsOpen || f.Diagnostics.XRay || f.Diagnostics.ShowStats || f.Diagnostics.Inspecting || Covered?.Invoke() == true)
            return false;

        long count = (long)columns * rows * cell.Width * cell.Height;
        if (count > MaxPixels || cell.Width < 2 || cell.Height < 4) return false;
        var protocol = f.NativeProtocol ?? ImageProtocol.Sixel;
        // Limit live bitmap traffic independently of the animation clock and
        // input loop. Holds and offline image exports sample their exact times.
        int budget = protocol == ImageProtocol.Sixel ? SixelPixelsPerSecond : RasterPixelsPerSecond;
        int rate = Math.Clamp(budget / (int)count, 1, Math.Min(Stage.Display.Fps, 15));
        double sample = f.Paused || !f.Capabilities.Interactive ? f.Seconds : Math.Floor(f.Elapsed.TotalSeconds * rate);
        var view = new Exposure(columns, rows, cell, protocol, tour ? Shot.Tour : (Shot)selected,
            movedAt, dark, showers, ping, pingAt, f.Paused, sample);
        if (backdrop?.Exposure != view)
        {
            var surface = DrawBay(f, (columns * cell.Width + 1) / 2, (rows * cell.Height + 3) / 4, seconds, dark, showers);
            backdrop = new NativeBackdrop(view, surface);
        }
        backdrop.Present(f);
        return true;
    }
}
