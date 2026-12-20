using System.Diagnostics;
using System.Text.Json;
using Masrah;
using Masrah.Charts;

if (Console.IsOutputRedirected) Console.OutputEncoding = new System.Text.UTF8Encoding(false);
const string usage = "pulse [--pid PID] [--record file.jsonl | --replay file.jsonl] [--otlp collector.jsonl | --listen PORT] [--snapshot]";
if (args.Contains("--help"))
{
    Console.WriteLine(usage + "\nUse --pid for a local .NET process, --listen for OTLP/HTTP JSON on loopback. F6 changes pages; arrows inspect and zoom, Home resets.");
    return 0;
}
try { return await RunAsync(); }
catch (Exception ex) when (ex is not OutOfMemoryException)
{
    Console.Error.WriteLine($"Pulse: {DisplayText.Sanitize(ex.Message)}");
    return 1;
}

async Task<int> RunAsync()
{
    var options = new Dictionary<string, string>();
    for (int i = 0; i < args.Length; i++)
    {
        var key = args[i];
        if (key == "--snapshot") continue;
        if (key is not ("--record" or "--replay" or "--otlp" or "--listen" or "--pid") || ++i == args.Length ||
            args[i].StartsWith("--", StringComparison.Ordinal) || !options.TryAdd(key, args[i])) throw new ArgumentException(usage);
    }
    var replay = options.GetValueOrDefault("--replay");
    var record = options.GetValueOrDefault("--record");
    var path = options.GetValueOrDefault("--otlp");
    int pid = options.TryGetValue("--pid", out var id) ? int.Parse(id) : Environment.ProcessId;
    if (pid < 1 || replay != null && options.Count != 1 || path != null && options.ContainsKey("--listen")) throw new ArgumentException(usage);
    await using var receiver = options.TryGetValue("--listen", out var port) ? new OtlpReceiver(int.Parse(port)) : null;
    var telemetry = path != null || receiver != null ? new Telemetry(path, receiver) : null;
    telemetry?.Refresh();
    int metricIndex = 0;
    SeriesChart? remote = null;
    using var process = Process.GetProcessById(pid);
    await using var attached = pid == Environment.ProcessId ? null : new ProcessCounters(pid);
    if (attached != null) await attached.Ready;
    using var output = record == null ? null : new StreamWriter(new FileStream(record, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
    var clock = Stopwatch.StartNew();
    var previous = Capture();
    var samples = new List<Sample>();
    var cpu = new List<double>();
    var memory = new List<double>();
    var allocation = new List<double>();
    var pauses = new List<double>();
    var filter = new TextField(80);
    bool paused = replay != null;
    var cpuChart = new SeriesChart { Style = SeriesStyle.Area }.Series("CPU %", cpu, Themes.Aurora.Primary);
    var heapChart = new SeriesChart().Series("Heap MiB", memory, Themes.Aurora.Secondary).Series("Allocated MiB/s", allocation, Themes.Aurora.Accent);
    var gcChart = new SeriesChart { Style = SeriesStyle.Area }.Series("GC pause ms", pauses, Themes.Aurora.Warning);
    foreach (var chart in new[] { cpuChart, heapChart, gcChart }) chart.AxisLabel = i => samples[i].Time.ToString("HH:mm:ss");
    if (replay != null)
    {
        foreach (var line in File.ReadLines(replay))
        {
            var item = JsonSerializer.Deserialize<Sample>(line);
            if (item.Processors < 1 || item.Seconds < 0 || samples.Count != 0 && item.Seconds < previous.Seconds)
                throw new InvalidDataException("Invalid runtime recording");
            Append(item);
        }
        if (samples.Count == 0) throw new InvalidDataException("Empty recording");
    }
    else Append(previous);

    var app = MasrahApp.Create();
    app.Title(replay != null ? "PULSE  ·  recording" : attached == null ? "PULSE  ·  local runtime" : $"PULSE  ·  PID {pid}  ·  {process.ProcessName}")
        .Theme(Themes.Aurora, Themes.Noir, Themes.Ember)
        .PageView("runtime", "Runtime", Runtime)
        .PageView("gc", "Collections", Collections)
        .PageView("log", "Sample log", Log, "filter");
    if (telemetry != null)
    {
        app.PageView("collector", "OpenTelemetry", Collector, "events")
            .Commands(Command.Create("metric", "Next metric", () => { metricIndex++; remote = null; }).Shortcut("F7"));
        app.Navigate("collector");
    }
    app.Commands(Command.Create("pause", "Pause / resume", () => paused = !paused).Shortcut("F2").When(() => replay == null),
        Command.Create("export", "Report", () =>
        {
            var file = $"pulse-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.json";
            try
            {
                using var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write);
                JsonSerializer.Serialize(stream, new { PeakCpu = cpu.Max(), PeakHeapMiB = memory.Max(), PauseMs = pauses.Sum(), Samples = samples });
                app.Notify("Saved " + file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { app.Notify("Report failed: " + ex.Message); }
        }).Shortcut("F8"));
    var stage = app.Build().WithMouse();
    if (args.Contains("--snapshot") || Console.IsOutputRedirected)
    {
        Console.WriteLine(stage.RenderAt(100, 30, TimeSpan.Zero).ToPlainText());
        return 0;
    }
    return await stage.RunAsync();

    Sample Capture()
    {
        process.Refresh();
        if (attached != null) return attached.Capture(clock.Elapsed.TotalSeconds, process.TotalProcessorTime.TotalSeconds);
        return new(DateTimeOffset.UtcNow, clock.Elapsed.TotalSeconds, process.TotalProcessorTime.TotalSeconds,
            GC.GetTotalMemory(false), GC.GetTotalAllocatedBytes(), GC.GetTotalPauseDuration().TotalMilliseconds,
            GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2), ThreadPool.ThreadCount,
            ThreadPool.PendingWorkItemCount, Environment.ProcessorCount);
    }

    void Append(Sample sample)
    {
        if (samples.Count == 0) previous = sample;
        var elapsed = Math.Max(.001, sample.Seconds - previous.Seconds);
        cpu.Add(Math.Clamp((sample.Cpu - previous.Cpu) * 100 / elapsed / Math.Max(1, sample.Processors), 0, 100));
        memory.Add(sample.Heap / 1048576d);
        allocation.Add((sample.Bytes - previous.Bytes) / elapsed / 1048576);
        pauses.Add(sample.Pause - previous.Pause);
        samples.Add(sample);
        if (samples.Count > 600)
        {
            samples.RemoveAt(0); cpu.RemoveAt(0); memory.RemoveAt(0); allocation.RemoveAt(0); pauses.RemoveAt(0);
        }
        output?.WriteLine(JsonSerializer.Serialize(sample));
        previous = sample;
    }

    Rect Header(Frame f, Rect area)
    {
        bool ended = attached is { Ended: true } || attached != null && process.HasExited;
        if (!paused && !ended)
        {
            if (clock.Elapsed.TotalSeconds - previous.Seconds >= 1)
            {
                Append(Capture());
                try { telemetry?.Refresh(); }
                catch (IOException ex) { app.Notify(ex.Message); }
            }
            f.RedrawAfter(TimeSpan.FromSeconds(Math.Max(.01, previous.Seconds + 1 - clock.Elapsed.TotalSeconds)));
        }
        f.Text(area.Row(0), $"{(ended ? "ENDED" : paused ? "HOLD" : "LIVE")}   {previous.Time:HH:mm:ss}   Pool {previous.Threads}   Queued {previous.Queued}   {samples.Count} samples",
            paused ? f.Theme.Warning : f.Theme.Success);
        return area.Below(1);
    }

    void Plot(Frame f, Rect area, SeriesChart chart, string name)
    {
        if (area.Height < 3) return;
        var body = f.Panel(area, name);
        foreach (var input in f.Input.Events) chart.Handle(input, body);
        chart.Draw(f.Canvas, body, f.Theme.Background);
    }

    void Runtime(Frame f, Rect area)
    {
        var body = Header(f, area);
        var mid = body.Height / 2;
        Plot(f, body.Row(0, mid), cpuChart, "Processor  /  ← → inspect   ↑ ↓ zoom");
        Plot(f, body.Below(mid), heapChart, "Managed memory");
    }

    void Collections(Frame f, Rect area)
    {
        var body = Header(f, area);
        f.Text(body.Row(1), $"Gen 0   {previous.Gen0}       Gen 1   {previous.Gen1}       Gen 2   {previous.Gen2}", f.Theme.Accent);
        Plot(f, body.Below(3), gcChart, "Time suspended per interval");
    }

    void Log(Frame f, Rect area)
    {
        var body = Header(f, area);
        f.Field("filter", body.Row(0, 4), filter, "Filter samples", "Time or metric");
        for (int i = samples.Count - 1, y = 5; i >= 0 && y < body.Height; i--)
        {
            string line = $"{samples[i].Time:HH:mm:ss}   CPU {cpu[i],5:F1}%   Heap {memory[i],6:F1} MiB   GC {pauses[i]:F2} ms   Pool {samples[i].Threads}";
            if (line.Contains(filter.Text, StringComparison.OrdinalIgnoreCase)) f.Text(body.Row(y++), line);
        }
    }

    void Collector(Frame f, Rect area)
    {
        var source = telemetry!;
        var body = Header(f, area);
        f.Text(area.Row(0), $"OTLP{receiver?.Label}   {source.Metrics.Count} metrics   {source.Events.Count} records   {source.Invalid} malformed   F7 next metric", f.Theme.Success);
        if (source.Metrics.Count > 0)
        {
            metricIndex %= source.Metrics.Count;
            var metric = source.Metrics.ElementAt(metricIndex);
            remote ??= new SeriesChart().Series("Value", metric.Value, f.Theme.Primary);
            var height = body.Height / 2;
            Plot(f, body.Row(0, height), remote, metric.Key);
            body = body.Below(height);
        }
        f.Field("events", body.Row(0, 4), filter, "Search logs and spans", "Severity, operation or attribute");
        for (int i = source.Events.Count - 1, y = 4; i >= 0 && y < body.Height; i--)
            if (source.Events[i].Contains(filter.Text, StringComparison.OrdinalIgnoreCase)) f.Text(body.Row(y++), source.Events[i]);
    }

}

readonly record struct Sample(DateTimeOffset Time, double Seconds, double Cpu, long Heap, long Bytes, double Pause,
    int Gen0, int Gen1, int Gen2, int Threads, long Queued, int Processors);
