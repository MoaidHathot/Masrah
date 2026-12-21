namespace Masrah;

/// <summary>Source detail for artwork. Terminal text and layout always stay in cells.</summary>
public enum Quality { Auto, Cells, Low, Medium, High, Native }

/// <summary>Settings copied when adaptive artwork is enabled. Fixed levels override the live controller.</summary>
public sealed class ArtworkOptions
{
    public Quality Level { get; set; } = Quality.Auto;
    public Quality Minimum { get; set; } = Quality.Cells;
    public Quality Maximum { get; set; } = Quality.Native;
    public int? TargetFps { get; set; }
    public bool SharpenOnPause { get; set; } = true;
    /// <summary>Total native source samples available to all artwork regions in a frame.</summary>
    public int MaxPixels { get; set; } = 2048 * 2048;
}

/// <summary>One controller per output. Stage feeds it automatically; custom loops call BeginFrame once per frame.</summary>
public sealed class ArtworkQuality
{
    private readonly Quality minimum, maximum;
    private readonly int maxPixels;
    private readonly bool sharpen;
    private readonly Action? invalidate;
    private Quality mode, ceiling, requested;
    private Quality automatic = Quality.Cells;
    private AdaptiveQuality? adaptive;
    private (Rect View, CellPixels Cell, ImageProtocol Protocol, int Fps) screen;
    private TimeSpan? last;
    private TimeSpan sampleAfter;
    private int frames, remaining;
    private double window;
    private bool available, live, sampled, usedDefault;

    public ArtworkQuality(ArtworkOptions? options = null) : this(options ?? new(), null) { }

    internal ArtworkQuality(ArtworkOptions options, Action? invalidate)
    {
        if (options.Minimum < Quality.Cells || options.Maximum > Quality.Native || options.Minimum > options.Maximum ||
            options.MaxPixels <= 0 || options.TargetFps is < 1 or > 240) throw new ArgumentOutOfRangeException(nameof(options));
        minimum = options.Minimum;
        maximum = ceiling = options.Maximum;
        maxPixels = options.MaxPixels;
        sharpen = options.SharpenOnPause;
        TargetFps = options.TargetFps;
        Mode = options.Level;
        this.invalidate = invalidate;
    }

    private int? TargetFps { get; }
    internal CellPixels Cell => screen.Cell;
    internal ImageProtocol Protocol => screen.Protocol;
    internal bool Moving => live;
    /// <summary>Temporarily use cells under a modal or inspection overlay, without losing the selection.</summary>
    public bool Suspended { get; set; }
    public Quality Mode
    {
        get => mode;
        set
        {
            if (value is < Quality.Auto or > Quality.Native) throw new ArgumentOutOfRangeException(nameof(value));
            if (value == mode) return;
            mode = value;
            Reset();
            invalidate?.Invoke();
        }
    }
    /// <summary>Highest effective level drawn this frame. Individual regions may request less.</summary>
    public Quality Level { get; private set; } = Quality.Cells;
    public int FramesPerSecond { get; private set; }
    public bool HasArtwork { get; private set; }
    public bool AtMaximum => Level > Quality.Cells && Level == ceiling;
    public static Quality Parse(string value) => value.ToLowerInvariant() switch
    {
        "auto" => Quality.Auto, "cells" => Quality.Cells, "low" => Quality.Low,
        "medium" => Quality.Medium, "high" => Quality.High, "native" => Quality.Native,
        _ => throw new ArgumentException("Detail must be auto, cells, low, medium, high or native.")
    };

    public string Label(int room = int.MaxValue)
    {
        var name = Level switch
        {
            Quality.Low => "LOW", Quality.Medium => "MEDIUM", Quality.High => "HIGH",
            Quality.Native => room >= 16 ? "NATIVE HD" : "HD", _ => "CELLS"
        };
        var prefix = Mode == Quality.Auto ? "AUTO" : "MANUAL";
        return prefix.Length + name.Length + 1 <= room ? $"{prefix} {name}" : $"{prefix[0]} {name}";
    }

    public void Step(int direction)
    {
        if (direction == 0) return;
        var current = Mode == Quality.Auto ? automatic : Mode;
        Mode = (Quality)Math.Clamp((int)current + Math.Sign(direction), (int)Quality.Cells, (int)ceiling);
    }

    public void Toggle() => Mode = (Mode == Quality.Auto ? automatic : Mode) == ceiling ? Quality.Cells : ceiling;

    /// <summary>Optional shortcuts. Call only where these keys belong to the artwork, outside text editing.</summary>
    public bool Handle(KeyInput key, bool plusMinus = true, bool toggle = true)
    {
        if (key.Control || key.Alt) return false;
        if (plusMinus && (key.Char is '+' or '=' || key.Key is ConsoleKey.Add or ConsoleKey.OemPlus)) Step(1);
        else if (plusMinus && (key.Char == '-' || key.Key is ConsoleKey.Subtract or ConsoleKey.OemMinus)) Step(-1);
        else if (key.Key == ConsoleKey.A) Mode = Quality.Auto;
        else if (toggle && key.Key == ConsoleKey.H) Toggle();
        else return false;
        return true;
    }

    internal void Reset()
    {
        adaptive = null;
        sampled = false;
        last = null;
        frames = FramesPerSecond = 0;
        window = 0;
    }

    /// <summary>Supply the previous presentation's cost and current monotonic start time.
    /// Pass a null protocol for cell-only output and interactive: false for deterministic renders.</summary>
    public void BeginFrame(Rect viewport, CellPixels? cell, ImageProtocol? protocol, TimeSpan elapsed,
        FrameTiming? previousTiming = null, int? targetFps = null, bool paused = false, bool interactive = true)
    {
        if (targetFps is < 1 or > 240) throw new ArgumentOutOfRangeException(nameof(targetFps));
        int fps = targetFps ?? TargetFps ?? 60;
        available = !Suspended && protocol.HasValue && cell is { IsValid: true, Width: >= 2, Height: >= 4 };
        live = available && interactive && !paused;
        var current = (viewport, cell.GetValueOrDefault(), protocol.GetValueOrDefault(), fps);
        if (available && current != screen)
        {
            Reset();
            screen = current;
        }
        if (live && adaptive is null && Mode == Quality.Auto)
        {
            var initial = (long)viewport.Width * viewport.Height > 12_000 || protocol != ImageProtocol.Sixel ? Quality.Low : Quality.Medium;
            adaptive = new(maximum - minimum, Math.Clamp(initial - minimum, 0, maximum - minimum), fps);
            // Exclude first-use compilation and initial static plate construction.
            sampleAfter = elapsed + TimeSpan.FromSeconds(.5);
        }
        if (live && HasArtwork && last is { } start && elapsed > start && previousTiming is { } timing)
        {
            var interval = elapsed - start;
            if (sampled && start >= sampleAfter) adaptive?.Observe(timing.Total, interval);
            window += interval.TotalSeconds;
            frames++;
            if (window >= .75)
            {
                FramesPerSecond = (int)Math.Round(frames / window);
                window = 0;
                frames = 0;
            }
        }
        else
        {
            window = 0;
            frames = FramesPerSecond = 0;
        }
        last = live ? elapsed : null;
        requested = Mode != Quality.Auto ? Mode : paused && sharpen ? maximum
            : interactive && adaptive != null ? minimum + adaptive.Level : Quality.Cells;
        HasArtwork = usedDefault = false;
        sampled = false;
        Level = Quality.Cells;
        remaining = maxPixels;
        ceiling = maximum;
    }

    internal Quality Resolve(Rect area, Quality? preference, bool eligible, bool still)
    {
        HasArtwork = true;
        const long outputLimit = (long)ImageGeometry.RasterLimit * ImageGeometry.RasterLimit;
        if (!available || !eligible || area.IsEmpty || (long)area.Width * area.Height > outputLimit / Cell.Width / Cell.Height)
            return Quality.Cells;
        if (preference == Quality.Auto) preference = null;
        var level = preference ?? requested;
        if (preference is null && Mode == Quality.Auto)
        {
            if (live && still && sharpen) level = maximum;
            if (!still) sampled = true;
        }
        if (level > maximum) level = maximum;
        var limit = maximum;
        while (limit > Quality.Cells && Cost(limit) > remaining) limit--;
        if (level > limit) level = preference is null && Mode == Quality.Auto ? limit : Quality.Cells;
        if (preference is null)
        {
            // A smaller, later region can exhaust the shared budget. It must
            // not turn the whole output's next + key into a drop to cells.
            if (!usedDefault || limit > ceiling) ceiling = limit;
            if (Mode == Quality.Auto && (!usedDefault || level > automatic)) automatic = level;
            usedDefault = true;
        }
        if (level > Quality.Cells) remaining -= (int)Cost(level);
        if (level > Level) Level = level;
        return level;

        long Cost(Quality q)
        {
            var density = Density(q);
            return ((long)area.Width * density.Width + 1) / 2 * (((long)area.Height * density.Height + 3) / 4) * 8;
        }
    }

    internal CellPixels Density(Quality level) => level switch
    {
        Quality.Medium => new(Math.Clamp(Cell.Width / 2, 2, 4), Math.Clamp(Cell.Height / 2, 4, 8)),
        Quality.High => new(Math.Max(2, (2 * Cell.Width + 1) / 3), Math.Max(4, (2 * Cell.Height + 1) / 3)),
        Quality.Native => Cell,
        _ => new(2, 4)
    };
}
