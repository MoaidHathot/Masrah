namespace Masrah;

/// <summary>Measures the undecorated scene. Terminal.Present separately measures actual output including the HUD.</summary>
public sealed partial class Spotlight
{
    private AnsiWriter? live;
    private AnsiWriter? diff;
    private AnsiWriter? full;
    private Canvas? overlay;
    private bool deferred;
    private float[] heat = [];
    private double sweep;
    private bool wasVisible;
    private readonly double[] ratios = new double[30];
    private double lastTick;
    private int samples;
    private double fps;
    private (ColorMode, bool, bool) settings;

    public bool XRay { get; set; }
    public bool ShowStats { get; set; }
    public RenderStats Scene => Measurement?.Stats ?? default;
    public int FullRepaintBytes { get; private set; }
    public double FramesPerSecond => fps;
    public double Savings => FullRepaintBytes == 0 ? 0 : 1 - (double)Scene.BytesWritten / FullRepaintBytes;
    public ReadOnlySpan<bool> Damage => Measurement is { } writer ? writer.Damage : default;

    private AnsiWriter? Measurement
    {
        get
        {
            if (deferred)
            {
                diff!.RenderUtf8(overlay!);
                deferred = false;
            }
            return live ?? diff;
        }
    }

    internal Canvas Apply(Canvas canvas, Frame frame, Terminal? terminal)
    {
        var goal = XRay ? 1 : 0;
        var travel = frame.Paused || frame.Snapshot ? 1 : frame.Delta.TotalSeconds * 1.5;
        sweep += Math.Clamp(goal - sweep, -travel, travel);
        if (sweep != goal) frame.RequestNextFrame();
        var hidden = !ShowStats && !XRay && !Inspecting && sweep == 0;
        if (hidden)
        {
            samples = 0;
            fps = 0;
            lastTick = frame.Elapsed.TotalSeconds;
            FullRepaintBytes = 0;
            // Normally Terminal.Present already measures exactly this scene.
            // On the closing frame its previous buffer still contains the HUD.
            if (!wasVisible && terminal is not null)
            {
                live = terminal.Writer;
                deferred = false;
                return canvas;
            }
        }

        var caps = terminal?.Capabilities;
        var next = (caps?.Colors ?? ColorMode.TrueColor, caps?.Hyperlinks ?? false, caps?.SynchronizedUpdates ?? false);
        if (diff is null || settings != next)
        {
            settings = next;
            diff = new(next.Item1, next.Item2, next.Item3);
            full = null;
            deferred = false;
        }
        if (live is not null)
        {
            diff.Remember(live);
            live = null;
        }
        if (deferred)
        {
            diff.Remember(overlay!);
            deferred = false;
        }
        if (terminal is not null)
        {
            diff.Sixels = terminal.Writer.Sixels;
            diff.Protocol = terminal.Writer.Protocol;
            diff.ImagePixels = terminal.Writer.ImagePixels;
            diff.SixelDisplayMode = terminal.Writer.SixelDisplayMode;
        }
        if (overlay is null || overlay.Width != canvas.Width || overlay.Height != canvas.Height)
        {
            overlay = new Canvas(canvas.Width, canvas.Height);
            heat = [];
        }
        if (hidden)
        {
            // Headless callers have no terminal writer. Snapshot the borrowed
            // canvas and only encode if someone actually asks for statistics.
            canvas.Cells.CopyTo(overlay.Cells, 0);
            overlay.Images.Clear();
            overlay.Images.AddRange(canvas.Images);
            deferred = true;
            wasVisible = false;
            return canvas;
        }
        var encodeStart = Inspecting ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        diff.RenderUtf8(canvas);
        if (Inspecting) EncodeTime = System.Diagnostics.Stopwatch.GetElapsedTime(encodeStart);
        full ??= new(next.Item1, next.Item2, next.Item3);
        full.Sixels = diff.Sixels;
        full.Protocol = diff.Protocol;
        full.ImagePixels = diff.ImagePixels;
        full.SixelDisplayMode = diff.SixelDisplayMode;
        full.Invalidate();
        FullRepaintBytes = full.RenderUtf8(canvas).Length;
        if (heat.Length == 0) heat = new float[canvas.Cells.Length];
        if (!wasVisible) { Array.Clear(heat); Array.Clear(ratios); }
        wasVisible = true;
        if (!frame.Paused && frame.Elapsed.TotalSeconds > lastTick)
        {
            samples++;
            var elapsed = frame.Elapsed.TotalSeconds - lastTick;
            if (elapsed >= 0.5)
            {
                fps = samples / elapsed;
                samples = 0;
                lastTick = frame.Elapsed.TotalSeconds;
            }
            ratios.AsSpan(1).CopyTo(ratios);
            ratios[^1] = 1 - Savings;
        }
        else if (frame.Paused)
        {
            samples = 0;
            lastTick = frame.Elapsed.TotalSeconds;
            fps = 0;
        }
        overlay.Ascii = canvas.Ascii;
        overlay.AsciiDecorationsOnly = canvas.AsciiDecorationsOnly;
        overlay.NativeImages = false;
        overlay.Clear(default);
        overlay.Blit(canvas);
        var edge = Easing.Smooth(sweep) * (canvas.Width + canvas.Height * 0.4 + 2);
        var fade = (float)Math.Exp(-frame.Delta.TotalSeconds * 6.5);
        var cold = Rgb.Hex(0x184359);
        var hot = Rgb.Hex(0x77fff0);
        var night = Rgb.Hex(0x030c19);
        for (var y = 0; y < canvas.Height; y++)
            for (var x = 0; x < canvas.Width; x++)
            {
                var i = y * canvas.Width + x;
                heat[i] = diff.Damage[i] ? 1 : frame.Paused ? 0 : heat[i] * fade;
                var d = edge - x - (canvas.Height - y) * 0.4;
                if (d < 0) continue;
                ref var cell = ref overlay.Cells[i];
                var amount = d < 1.5 && sweep < 1 ? 1 : heat[i];
                var ink = Rgb.Lerp(night, cold, 0.15 + cell.Foreground.Luminance);
                var paper = Rgb.Lerp(night, cold, cell.Background.Luminance);
                cell = cell with { Foreground = Rgb.Lerp(ink, Rgb.White, amount), Background = Rgb.Lerp(paper, hot, amount * 0.85), Link = null };
            }
        if (canvas.Width >= 36 && canvas.Height >= 8)
        {
            var extended = canvas.Height >= 12;
            var box = new Rect(1, 1, 34, extended ? 8 : 6);
            overlay.Box(box, hot, night, BoxStyle.Rounded);
            overlay.Text(3, 1, " SPOTLIGHT / SCENE ", hot, CellStyle.Bold);
            overlay.Text(3, 2, $"Changed {Scene.ChangedCells,8} / {Scene.TotalCells,-8}", Rgb.White);
            overlay.Text(3, 3, $"Delta   {Scene.BytesWritten,8} bytes", hot);
            overlay.Text(3, 4, $"Full    {FullRepaintBytes,8} bytes", Rgb.White);
            overlay.Text(3, 5, $"Saved   {Savings * 100,7:F1}%", frame.Theme.Warning);
            if (extended)
            {
                var bars = canvas.Ascii ? " .:-=+#%@" : " ▁▂▃▄▅▆▇█";
                overlay.Text(3, 6, $"Rate    {fps,7:F1} frames/s", Rgb.White);
                for (var i = 0; i < ratios.Length; i++)
                    overlay.Set(i + 3, 7, bars[Math.Clamp((int)Math.Ceiling(8 * ratios[i]), 0, 8)], hot);
            }
        }
        if (Inspecting) Inspect(overlay, canvas, frame);
        return overlay;
    }
}
