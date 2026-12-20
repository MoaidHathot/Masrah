using System.Diagnostics;
using Masrah;
using Masrah.Playground;
using System.Text.Json;

if (args is ["--idle", var pid])
{
    using var process = Process.GetProcessById(int.Parse(pid, System.Globalization.CultureInfo.InvariantCulture));
    var watch = Stopwatch.StartNew();
    var cpu = process.TotalProcessorTime;
    await Task.Delay(1500);
    process.Refresh();
    Console.WriteLine(JsonSerializer.Serialize(new { elapsedMs = watch.Elapsed.TotalMilliseconds,
        cpuMs = (process.TotalProcessorTime - cpu).TotalMilliseconds, process.WorkingSet64 }));
    return;
}

if (args is ["--soak", var seconds, var destination, ..])
{
    int duration = int.Parse(seconds, System.Globalization.CultureInfo.InvariantCulture);
    if (duration is < 1 or > 86400) throw new ArgumentOutOfRangeException(nameof(seconds));
    int fps = args.Length == 4 ? int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 0;
    if (fps is < 0 or > 240 || args.Length > 4) throw new ArgumentException("Usage: --soak seconds path [fps]");
    using var process = Process.GetCurrentProcess();
    using var report = new StreamWriter(destination) { AutoFlush = true };
    var stage = new Gallery().Create(Options.Parse(["station"]));
    var writer = new AnsiWriter();
    var watch = Stopwatch.StartNew();
    int frame = 0, next = 1;
    var pacer = new FramePacer(fps);
    long wire = 0;
    while (watch.Elapsed.TotalSeconds < duration)
    {
        if (fps > 0 && !pacer.IsDue(watch.Elapsed.TotalSeconds))
        {
            Thread.Sleep(Math.Max(1, (int)Math.Ceiling(1000 * (pacer.NextFrame - watch.Elapsed.TotalSeconds))));
            continue;
        }
        var (columns, rows) = (frame / 600 % 3) switch { 0 => (120, 40), 1 => (512, 72), _ => (90, 200) };
        var canvas = stage.RenderAt(columns, rows, watch.Elapsed);
        wire += writer.RenderUtf8(canvas).Length;
        if (fps > 0) pacer.Presented(watch.Elapsed.TotalSeconds);
        frame++;
        if (watch.Elapsed.TotalSeconds < next && frame != 1) continue;
        process.Refresh();
        report.WriteLine(JsonSerializer.Serialize(new { frame, columns, rows, seconds = watch.Elapsed.TotalSeconds, wire,
            process.WorkingSet64, process.PeakWorkingSet64, cpuSeconds = process.TotalProcessorTime.TotalSeconds,
            heap = GC.GetTotalMemory(false), allocated = GC.GetTotalAllocatedBytes() }));
        next = (int)watch.Elapsed.TotalSeconds + 1;
    }
    stage.EndSession();
    return;
}

if (args is ["--report", var file])
{
    var rows = new List<object>();
    using var process = Process.GetCurrentProcess();
    var start = Stopwatch.StartNew();
    foreach (var (name, width, height) in new[] { ("station",120,40), ("forms",120,40), ("prism",120,40),
        ("train",120,40), ("acre",120,40), ("soundings",120,40), ("station",512,72) })
    {
        var stage = new Gallery().Create(Options.Parse([name]));
        var writer = new AnsiWriter();
        var costs = new double[360];
        long allocated = 0, wire = 0;
        for (int i = -60; i < costs.Length; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long timestamp = Stopwatch.GetTimestamp();
            var frame = stage.RenderAt(width, height, TimeSpan.FromSeconds((i + 60) / 60d));
            var length = writer.RenderUtf8(frame).Length;
            if (i < 0) continue;
            costs[i] = Stopwatch.GetElapsedTime(timestamp).TotalMicroseconds;
            wire += length;
            allocated += GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Array.Sort(costs);
        double Quantile(double q) => costs[(int)Math.Ceiling(costs.Length * q) - 1];
        rows.Add(new { name, width, height, p50Us = Quantile(.5), p95Us = Quantile(.95), p99Us = Quantile(.99),
            uiBytesPerFrame = allocated / costs.Length, wireBytesPerFrame = wire / costs.Length });
        stage.EndSession();
    }
    var pixels = new byte[320 * 180 * 3];
    new Random(42).NextBytes(pixels);
    var image = new RgbImage(320, 180, pixels);
    var encode = Stopwatch.GetTimestamp();
    int sixelBytes = new SixelEncoder().Encode(image, 320, 180).Length;
    var sixelMs = Stopwatch.GetElapsedTime(encode).TotalMilliseconds;
    process.Refresh();
    var packages = Directory.Exists("artifacts/packages") ? Directory.GetFiles("artifacts/packages", "*.nupkg")
        .ToDictionary(p => Path.GetFileName(p)!, p => new FileInfo(p).Length) : [];
    File.WriteAllText(file, JsonSerializer.Serialize(new { runtime = Environment.Version.ToString(),
        architecture = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(),
        durationMs = start.ElapsedMilliseconds, process.PeakWorkingSet64, sixelMs, sixelBytes, packages, rows },
        new JsonSerializerOptions { WriteIndented = true }));
    return;
}

// Keep this driver compatible with 39f3520. Use identical binaries under
// each Playground, in separate processes, for paired before/after runs.
foreach (var name in args.Length > 0 ? args : ["station", "forms", "prism", "train", "acre", "soundings"])
{
    var stage = new Gallery().Create(Options.Parse([name]));
    var writer = new AnsiWriter();
    var samples = new double[7];
    long allocated = 0, size = 0;
    const int frames = 120;
    var tick = 0;
    for (var pass = -2; pass < samples.Length; pass++)
    {
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < frames; i++)
        {
            var canvas = stage.RenderAt(120, 40, TimeSpan.FromSeconds(tick++ / 60.0));
            var n = writer.RenderUtf8(canvas).Length;
            if (pass >= 0) size += n;
        }
        if (pass < 0) continue;
        samples[pass] = Stopwatch.GetElapsedTime(start).TotalMicroseconds / frames;
        allocated += GC.GetAllocatedBytesForCurrentThread() - bytes;
    }
    Array.Sort(samples);
    Console.WriteLine($"{name,-12} median {samples[3],8:F1} us, {allocated / frames / samples.Length,6} UI bytes/frame, {size,10} total wire bytes");
}
