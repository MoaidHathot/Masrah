using System.Numerics;

namespace Masrah.Examples;

public sealed partial class Soundings
{
    // Three RGB float planes (scene, land, light) plus the immutable presentation.
    // Bound the whole composition, not just the individual transport packets.
    private const int MaxPixels = 2048 * 2048;
    private ImageTiles? backdrop;
    private Exposure exposure;
    private AdaptiveQuality? adaptive;
    private SoundingsDetail automatic = SoundingsDetail.Cells;
    private SoundingsDetail ceiling = SoundingsDetail.Native;
    private Screen calibrated;
    private TimeSpan? previousLive;
    private TimeSpan sampleAfter;
    private double fpsWindow;
    private int fpsFrames, liveFps;
    internal Func<bool>? Covered { get; set; }

    private readonly record struct Screen(int Columns, int Rows, CellPixels Cell, ImageProtocol Protocol, int Fps);
    private readonly record struct Exposure(Screen Screen, SoundingsDetail Level, CellPixels Samples, bool Tiled,
        Shot Camera, double MoveStart, bool Dark, bool Rain, Vector2 Ping, double PingStart, double Sample);

    private void ResetPicture()
    {
        backdrop = null;
        bay = null;
        adaptive = null;
        automatic = SoundingsDetail.Cells;
        ceiling = SoundingsDetail.Native;
        previousLive = null;
    }

    private static CellPixels Density(SoundingsDetail level, CellPixels cell) => level switch
    {
        SoundingsDetail.Low => new(2, 4),
        SoundingsDetail.Medium => new(Math.Clamp(cell.Width / 2, 2, 4), Math.Clamp(cell.Height / 2, 4, 8)),
        SoundingsDetail.High => new(Math.Max(2, (2 * cell.Width + 1) / 3), Math.Max(4, (2 * cell.Height + 1) / 3)),
        _ => cell
    };

    private static SoundingsDetail Highest(Screen screen)
    {
        for (var level = SoundingsDetail.Native; level >= SoundingsDetail.Low; level--)
        {
            var pitch = Density(level, screen.Cell);
            if ((long)screen.Columns * screen.Rows * pitch.Width * pitch.Height <= MaxPixels) return level;
        }
        return SoundingsDetail.Cells;
    }

    private void Measure(Frame f, Screen screen, bool live)
    {
        if (Detail != SoundingsDetail.Auto || screen != calibrated) adaptive = null;
        if (live && Detail == SoundingsDetail.Auto && adaptive is null)
        {
            int initial = screen.Columns * screen.Rows > 12_000 || screen.Protocol != ImageProtocol.Sixel ? 1 : 2;
            int highest = ceiling - SoundingsDetail.Cells;
            adaptive = new(highest, Math.Min(initial, highest), screen.Fps);
            calibrated = screen;
            // First-use JIT and painting the static Seattle plate can take
            // longer than several steady frames. Don't learn from that burst.
            sampleAfter = f.Elapsed + TimeSpan.FromSeconds(.5);
            previousLive = null;
        }
        if (live && previousLive is { } last && f.PreviousTiming is { } timing)
        {
            var interval = f.Elapsed - last;
            if (last >= sampleAfter) adaptive?.Observe(timing.Total, interval);
            fpsWindow += interval.TotalSeconds;
            fpsFrames++;
            if (fpsWindow >= .75)
            {
                liveFps = (int)Math.Round(fpsFrames / fpsWindow);
                fpsWindow = 0;
                fpsFrames = 0;
            }
        }
        else
        {
            fpsWindow = 0;
            fpsFrames = liveFps = 0;
        }
        previousLive = live ? f.Elapsed : null;
    }

    private bool DrawNative(Frame f, int columns, int rows, double seconds, bool dark, bool showers)
    {
        if (!f.Canvas.NativeImages || f.CellSize is not { IsValid: true, Width: >= 2, Height: >= 4 } cell ||
            f.Capabilities.Colors == ColorMode.None || Stage.Display.Image == "blocks" ||
            guide.Open || helm.IsOpen || f.Diagnostics.XRay || f.Diagnostics.ShowStats || f.Diagnostics.Inspecting || Covered?.Invoke() == true ||
            (long)columns * rows * cell.Width * cell.Height > 4L * MaxPixels)
        {
            previousLive = null;
            liveFps = 0;
            return false;
        }

        var screen = new Screen(columns, rows, cell, f.NativeProtocol ?? ImageProtocol.Sixel, Stage.Display.Fps);
        bool live = f.Capabilities.Interactive && !f.Paused;
        ceiling = Highest(screen);
        Measure(f, screen, live);
        // Hold sharpens the still, without changing the live controller's level.
        // Headless animation has no timing feedback and stays deterministic.
        if (Detail == SoundingsDetail.Auto)
            automatic = f.Paused ? ceiling : SoundingsDetail.Cells + (adaptive?.Level ?? 0);
        var level = SelectedDetail;
        if (level == SoundingsDetail.Cells || level > ceiling) return false;

        var samples = Density(level, cell);
        // Split large raster animations to reuse patches of land and sky. With
        // moving water Sixel's extra per-tile palettes cost more than they save;
        // on that transport use the largest cell-aligned tiles that fit.
        bool tiled = live && screen.Protocol != ImageProtocol.Sixel && columns * rows * samples.Width * samples.Height >= 250_000;
        var view = new Exposure(screen, level, samples, tiled, tour ? Shot.Tour : (Shot)selected,
            movedAt, dark, showers, ping, pingAt, f.Seconds);
        if (backdrop is null || exposure != view)
        {
            if (backdrop is null || exposure.Screen != screen || exposure.Samples != samples || exposure.Tiled != tiled)
                backdrop = new(columns, rows, samples, cell, screen.Protocol,
                    tiled ? (columns + 7) / 8 : columns, tiled ? (rows + 7) / 8 : rows);
            var surface = DrawBay(f, backdrop.SurfaceColumns, backdrop.SurfaceRows, seconds, dark, showers);
            backdrop.Capture(surface);
            exposure = view;
        }
        backdrop.Present(f.Canvas);
        return true;
    }

    private string DetailLabel(int room)
    {
        var name = !NativeView ? "CELLS" : exposure.Level switch
        {
            SoundingsDetail.Low => "LOW",
            SoundingsDetail.Medium => "MEDIUM",
            SoundingsDetail.High => "HIGH",
            _ => room >= 16 ? "NATIVE HD" : "HD"
        };
        var mode = Detail == SoundingsDetail.Auto ? "AUTO" : "MANUAL";
        return mode.Length + name.Length + 1 <= room ? $"{mode} {name}" : $"{mode[0]} {name}";
    }
}
