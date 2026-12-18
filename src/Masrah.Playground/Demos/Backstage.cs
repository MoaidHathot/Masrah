using System.Diagnostics;
using Masrah.Workspaces;

namespace Masrah.Playground;

/// <summary>Sample only this process. No command lines, titles, environment values or other processes.</summary>
public sealed class Backstage : Scene
{
    private readonly double[] cpu = new double[60], memory = new double[60];
    private readonly Chart cpuChart, memoryChart;
    private readonly LogViewer events = new("samples", 240);
    private readonly Tabs tabs = Tabs.Create("metric").Options("CPU", "Working set", "Managed heap");
    private readonly double[] heap = new double[60];
    private readonly Chart heapChart;
    private double next;
    private bool freeze;
    private TimeSpan previous;
    private long timestamp;
    public int Samples { get; private set; }
    public Backstage()
    {
        tabs.SelectedIndex = 1;
        cpuChart = Chart.Bars(cpu);
        memoryChart = Chart.Bars(memory);
        heapChart = Chart.Bars(heap);
    }
    public override void Enter() { next = 0; timestamp = 0; }
    public override void OnKey(KeyInput key)
    {
        if (key.Key == ConsoleKey.P) freeze = !freeze;
        if (key.Key == ConsoleKey.R) { next = 0; freeze = false; }
    }
    private void Sample()
    {
        using var proc = Process.GetCurrentProcess();
        var now = Stopwatch.GetTimestamp();
        var processor = proc.TotalProcessorTime;
        var load = timestamp == 0 ? 0 : (processor - previous).TotalSeconds / Stopwatch.GetElapsedTime(timestamp, now).TotalSeconds;
        timestamp = now;
        previous = processor;
        void Add(double[] series, double value) { series.AsSpan(1).CopyTo(series); series[^1] = value; }
        Add(cpu, 100 * load / Environment.ProcessorCount);
        Add(memory, proc.WorkingSet64 / 1048576.0);
        Add(heap, GC.GetTotalMemory(false) / 1048576.0);
        events.Append($"{++Samples:D4}  CPU {cpu[^1],5:F1}%   RSS {memory[^1],7:F1} MiB   GC {heap[^1],7:F1} MiB   Workers {ThreadPool.ThreadCount}");
    }
    public override void Draw(Frame f)
    {
        if (f.Elapsed.TotalSeconds >= next && !freeze) { Sample(); next = f.Elapsed.TotalSeconds + 1; }
        if (!freeze) f.RedrawAfter(TimeSpan.FromSeconds(Math.Max(.05, next - f.Elapsed.TotalSeconds)));
        f.Text(f.Bounds, $" BACKSTAGE   /   MASRAH PROCESS   {(freeze ? "HOLD" : "LIVE")}", f.Theme.Primary, CellStyle.Bold);
        var body = f.Bounds.Row(2, f.Bounds.Height - 4).Inset(2, 0);
        if (body.IsEmpty) return;
        f.Widget(tabs, body.Row(0));
        var chart = tabs.SelectedIndex switch { 1 => memoryChart, 2 => heapChart, _ => cpuChart };
        var n = Math.Max(2, body.Height / 3);
        f.Widget(chart, body.Row(2, n));
        f.Text(body.Row(n + 3), $"CPU {cpu[^1]:F1}%    working set {memory[^1]:F1} MiB    managed {heap[^1]:F1} MiB", f.Theme.Accent);
        f.Widget(events, body.Below(n + 5));
        f.Text(f.Bounds.Row(f.Bounds.Height - 1), " Arrows choose graph   Tab history   End follow   P freeze   R refresh", f.Theme.Muted);
    }
}
