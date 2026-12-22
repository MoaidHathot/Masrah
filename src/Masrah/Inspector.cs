using System.Diagnostics;

namespace Masrah;

public sealed partial class Spotlight
{
    private readonly double[] history = new double[120];
    private readonly List<string> reasons = [];
    private int count, cursor;
    public bool Inspecting { get; set; }
    /// <summary>Collect timings and routing information without drawing the inspector overlay.</summary>
    public bool Profiling { get; set; }
    private long allocationStart;
    public long AllocatedBytes { get; private set; }
    public string? Selection { get; private set; }
    public string? InputRoute { get; internal set; }
    public IReadOnlyList<string> ActiveAnimations => reasons;
    public TimeSpan UpdateTime { get; private set; }
    public TimeSpan DrawTime { get; private set; }
    public TimeSpan EncodeTime { get; private set; }
    public void Select(string? id) => Selection = id;
    internal void Requested(string reason) { if (reasons.Count < 64 && !reasons.Contains(reason)) reasons.Add(reason); }
    internal long BeginTiming()
    {
        regions.Clear();
        reasons.Clear();
        InputRoute = null;
        allocationStart = GC.GetAllocatedBytesForCurrentThread();
        return Stopwatch.GetTimestamp();
    }
    internal void Measure(long start, long draw)
    {
        UpdateTime = Stopwatch.GetElapsedTime(start, draw);
        DrawTime = Stopwatch.GetElapsedTime(draw);
        AllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocationStart;
        history[cursor] = (UpdateTime + DrawTime).TotalMilliseconds;
        cursor = (cursor + 1) % history.Length;
        count = Math.Min(history.Length, count + 1);
    }
    public double Percentile(double percentile)
    {
        if (count == 0) return 0;
        Span<double> sorted = stackalloc double[count];
        history.AsSpan(0, count).CopyTo(sorted);
        sorted.Sort();
        return sorted[Math.Clamp((int)Math.Ceiling(count * percentile / 100) - 1, 0, count - 1)];
    }
    private void Inspect(Canvas target, Canvas scene, Frame frame)
    {
        var t = frame.Theme;
        var input = frame.Input;
        var id = Selection ?? input.Hovered ?? input.Focused;
        ControlInfo? selected = null;
        for (var i = 0; i < input.ControlCount; i++)
        {
            var info = input.Inspect(i);
            if (info.Id == id) selected = info;
            var area = info.Area.Intersect(target.Bounds);
            if (area.IsEmpty) continue;
            if (area.Height >= 2) target.Box(area, info.Id == id ? t.Accent : t.Primary);
            target.Text(area.X, area.Y, $"{i + 1}:{info.Id}", t.Background, CellStyle.Bold, area.Width, t.Primary);
        }
        foreach (var hit in scene.Hotspots)
            if (!hit.Area.IsEmpty) target.Set(hit.Area.X, hit.Area.Y, '+', t.Accent);
        var width = Math.Min(51, target.Width);
        var box = new Rect(target.Width - width, 0, width, Math.Min(target.Height, 16 + Math.Min(6, regions.Count)));
        target.Box(box, t.Accent, t.Panel);
        var areaText = box.Inset(1, 1);
        void Row(int row, string value)
        {
            if (row < areaText.Height) target.Text(areaText.X, areaText.Y + row, value, t.Text, maxWidth: areaText.Width);
        }
        Row(0, "SPOTLIGHT / INSPECT    click pick    F12 close");
        Row(1, $"Update {UpdateTime.TotalMilliseconds:F2}ms  Layout+draw {DrawTime.TotalMilliseconds:F2}ms");
        Row(2, $"CPU p95 {Percentile(95):F2}ms   Diff {EncodeTime.TotalMilliseconds:F2}ms");
        Row(3, $"Sixel cache {diff!.CachedSixels} packets / {diff.CachedSixelBytes} B");
        Row(4, $"Focus {input.Focused}   Group {input.FocusedGroup}");
        Row(5, $"Input: {InputRoute}   Modal: {input.Modal}");
        Row(6, $"{input.ControlCount} controls   {scene.Hotspots.Count} hit regions");
        if (selected is { } item)
        {
            Row(7, $"{item.Role} #{item.Id}  {item.Label}");
            Row(8, $"At {item.Area.X},{item.Area.Y}    {item.Area.Width} x {item.Area.Height}");
        }
        if (id != null && frame.Semantics?.Find(id) is { } node)
            Row(7, $"{node.Role} #{node.Id}   {node.State}");
        Row(9, "Motion: " + string.Join(", ", reasons));
        Row(10, $"{frame.Capabilities.Colors}   {frame.NativeProtocol?.ToString() ?? "cell graphics"}");
        Row(11, $"Input {InputTime.TotalMilliseconds:F2}ms / {PendingInput} events / {CoalescedInput} merged");
        Row(12, $"Text {Transport.ControlAndTextBytes} B / graphics {Transport.GraphicsBytes} B / {Transport.Reused} reused");
        Row(13, "WHY REDRAW?   region / cause / cells / ms");
        int irow = 14;
        foreach (var r in regions.OrderByDescending(r => r.Duration).Take(6))
            Row(irow++, $"{r.Id}  {r.Cause}  {r.PaintedCells}  {r.Duration.TotalMilliseconds:F2}");
    }
}
