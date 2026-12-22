using System.Diagnostics;
using Masrah;
using Masrah.Playground;
using Masrah.Testing;

if (Console.IsOutputRedirected) Console.OutputEncoding = new System.Text.UTF8Encoding(false);
if (args.Contains("--help"))
{
    Console.WriteLine("masrah-devtools [exhibit] [--replay trace.json] [--compare other.json] [--split] [--snapshot]\nmasrah-devtools --attach name [--snapshot]\nmasrah-devtools compatibility [--snapshot]\nSpace play, arrows step and select, D changes, S split.");
    return 0;
}
try
{
    if (args.FirstOrDefault() == "compatibility")
    {
        var lab = Stage.Create().WithDisplay(new(NoMouse: false) { EnhancedKeyboard = true, ExtendedReports = true, ProbeTextSizing = true })
            .AddScene(new Doctor { Laboratory = true });
        if (args.Contains("--snapshot") || Console.IsOutputRedirected)
        {
            Console.WriteLine(lab.RenderAt(94, 30, TimeSpan.Zero, snapshot: true).ToPlainText());
            return 0;
        }
        return await lab.RunAsync();
    }
    if (Array.IndexOf(args, "--attach") is >= 0 and var attach)
        return await LiveView.RunAsync(args.ElementAtOrDefault(attach + 1) ?? throw new ArgumentException("Provide a shared session name."),
            Console.IsOutputRedirected || args.Contains("--snapshot"));
    var exhibit = args.FirstOrDefault() is { } first && !first.StartsWith('-') ? first : "forms";
    Replay? Trace(string option)
    {
        int i = Array.IndexOf(args, option);
        if (i < 0) return null;
        using var stream = File.OpenRead(args.ElementAtOrDefault(i + 1) ?? throw new ArgumentException($"Missing input for {option}"));
        return Replay.Load(stream);
    }
    var trace = Trace("--replay");
    var reference = Trace("--compare");
    StageTest Create(bool ascii = false)
    {
        var target = new Gallery().Create(Options.Parse(ascii ? [exhibit, "--ascii"] : [exhibit]));
        target.Diagnostics.Profiling = true;
        return StageTest.Create(target).WithSize(80, 24);
    }
    bool split = args.Contains("--split");
    var current = Create();
    var comparison = Create(split && reference == null);
    var count = trace?.Steps.Count ?? 600;
    if (count == 0) throw new InvalidDataException("No recorded frames");
    int frame = 0, drawn = -1, selection = 0, changes = 0;
    long bytes = 0;
    double micros = 0;
    bool playing = false, diff = reference != null, reset = false;
    CanvasCapture? previous = null, capture = null, baseline = null;
    var stage = Stage.Create().Draw(Draw);
    if (args.Contains("--snapshot") || Console.IsOutputRedirected)
    {
        Console.WriteLine(stage.RenderAt(120, 32, TimeSpan.Zero).ToPlainText());
        return 0;
    }
    return await stage.RunAsync();

    void Step(StageTest target, Replay? recording, int index)
    {
        if (recording == null) target.Advance(TimeSpan.FromSeconds(index == 0 ? 0 : 1d / 60));
        else if (index < recording.Steps.Count) new Replay { Steps = [recording.Steps[index]] }.Play(target);
    }

    void Draw(Frame f)
    {
        foreach (var e in f.Input.Events)
        {
            if (e is not KeyInput { Kind: not KeyEventKind.Release } k) continue;
            switch (k.Key)
            {
                case ConsoleKey.Spacebar: playing = !playing; break;
                case ConsoleKey.RightArrow: frame++; playing = false; break;
                case ConsoleKey.LeftArrow: frame--; playing = false; break;
                case ConsoleKey.Home: frame = 0; playing = false; break;
                case ConsoleKey.Tab or ConsoleKey.DownArrow: selection++; break;
                case ConsoleKey.UpArrow: selection = Math.Max(0, selection - 1); break;
                case ConsoleKey.D: diff = !diff; break;
                case ConsoleKey.S: split = !split; reset = true; break;
            }
        }
        frame = Math.Clamp(frame, 0, count - 1);
        if (frame < drawn || reset)
        {
            current.Stage.EndSession(); comparison.Stage.EndSession();
            current = Create(); comparison = Create(split && reference == null);
            reset = false;
            drawn = -1; previous = capture = baseline = null;
        }
        var until = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 30;
        while (drawn < frame)
        {
            drawn++;
            var start = Stopwatch.GetTimestamp();
            var before = GC.GetAllocatedBytesForCurrentThread();
            Step(current, trace, drawn);
            bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            micros = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            previous = capture;
            capture = new CanvasCapture(current.Canvas, current.Writer);
            if (reference != null && drawn < reference.Steps.Count || split && reference == null)
            {
                Step(comparison, reference ?? trace, drawn);
                baseline = new CanvasCapture(comparison.Canvas);
            }
            else baseline = reference == null ? previous : null;
            changes = baseline?.Differences(capture).Count() ?? 0;
            if (drawn < frame && Stopwatch.GetTimestamp() >= until)
            {
                f.Text(f.Bounds, $"Reconstructing {drawn + 1} / {frame + 1}…", f.Theme.Primary);
                f.RequestNextFrame();
                return;
            }
        }
        var nodes = current.Tree.Nodes;
        selection %= nodes.Count;
        var node = nodes[selection];
        var area = f.Bounds;
        f.Text(area.Row(0), $"DEVTOOLS  /  {exhibit}     {frame + 1}/{count}    {micros:F0} µs   {bytes:N0} B allocated   {current.Stats.BytesWritten:N0} B wire   Δ {(baseline == null ? "—" : changes)}", f.Theme.Primary);
        var timings = current.Stage.Diagnostics;
        f.Text(area.Row(1), $"Update {timings.UpdateTime.TotalMicroseconds:F0} µs   Draw {timings.DrawTime.TotalMicroseconds:F0} µs   P95 {timings.Percentile(95):F2} ms   Animations: {string.Join(", ", timings.ActiveAnimations)}", f.Theme.Muted);
        var (elements, preview) = area.Row(3, area.Height - 6).SplitLeft(split ? 0 : Math.Min(32, area.Width / 3), 1);
        if (split && baseline != null)
        {
            var (left, right) = preview.SplitLeft(preview.Width / 2, 1);
            preview = left;
            f.Text(left.Row(0), "Current", f.Theme.Secondary);
            f.Text(right.Row(0), reference == null ? "ASCII" : "Comparison", f.Theme.Secondary);
            preview = preview.Below(1);
            right = right.Below(1);
            for (int y = 0; y < Math.Min(right.Height, baseline.Height); y++)
                for (int x = 0; x < Math.Min(right.Width, baseline.Width); x++)
                {
                    var cell = baseline[x, y];
                    if (!cell.IsContinuation) f.Canvas.Text(right.X + x, right.Y + y, cell.Cluster ?? cell.Glyph.ToString(), cell.Foreground,
                        cell.Style, right.Width - x, cell.Background);
                }
        }
        for (int y = 0, i = Math.Max(0, selection - elements.Height + 1); y < elements.Height && i < nodes.Count; i++, y++)
            f.Text(elements.Row(y), $"{nodes[i].Role}  {nodes[i].Id}", i == selection ? f.Theme.Accent : f.Theme.Muted);
        for (int y = 0; y < Math.Min(preview.Height, capture!.Height); y++)
            for (int x = 0; x < Math.Min(preview.Width, capture.Width); x++)
            {
                var cell = capture[x, y];
                if (cell.IsContinuation) continue;
                bool changed = diff && baseline != null && (x >= baseline.Width || y >= baseline.Height || cell != baseline[x, y]);
                f.Canvas.Text(preview.X + x, preview.Y + y, cell.Cluster ?? cell.Glyph.ToString(), cell.Foreground, cell.Style,
                    preview.Width - x, changed ? f.Theme.Danger : selection > 0 && node.Bounds.Contains(x, y) ? f.Theme.Secondary : cell.Background);
            }
        var bounds = node.Bounds;
        f.Text(area.Row(area.Height - 3), $"{node.Label}   {bounds.X},{bounds.Y}   {bounds.Width}×{bounds.Height}    {node.State}", f.Theme.Secondary);
        if (trace != null) f.Text(area.Row(area.Height - 2), "Input: " + string.Join(", ", trace.Steps[frame].Events.Select(e => e.Kind)) + " → " + timings.InputRoute);
        f.Text(area.Row(area.Height - 1), "Space Play   ← → Frame   Home Restart   ↑ ↓ Element   D Changes   S Split   Esc Close", f.Theme.Primary);
        if (playing && frame + 1 < count) { frame++; f.RequestNextFrame(); }
        else playing = false;
    }
}
catch (Exception e) when (e is IOException or InvalidDataException or TimeoutException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine("DevTools: " + DisplayText.Sanitize(e.Message));
    return 2;
}
