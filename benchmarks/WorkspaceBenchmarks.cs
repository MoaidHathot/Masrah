using BenchmarkDotNet.Attributes;
using Masrah;
using Masrah.Workspaces;

[MemoryDiagnoser]
public class WorkspaceBenchmarks
{
    private readonly DataGrid<int> grid = new("rows", Enumerable.Range(0, 100000).ToArray(),
        new("row", 12, i => i.ToString()), new("text", Track.Fill(), i => i % 2 == 0 ? "even" : "odd"));
    private readonly LogViewer log = new("events");
    private readonly CachedArtwork artwork = new(120, 40, (s, area) => s.SetPixel(area.X * 2, area.Y * 4, Rgb.Cyan));
    private readonly Form form = Form.Create("register");
    private readonly Stage gridStage = Stage.Create(), logStage = Stage.Create(), cacheStage = Stage.Create(), formStage = Stage.Create();
    private readonly InputEvent[] moves = Enumerable.Range(0, 120).Select(x => (InputEvent)new MouseInput(MouseKind.Move, 3, x, x % 38)).ToArray();
    private readonly AnsiWriter writer = new();
    private int iteration;
    [GlobalSetup]
    public void Setup()
    {
        for (var i = 0; i < 100; i++) form.Text($"field{i}", $"Name {i}");
        gridStage.Draw(f => f.Render(grid));
        logStage.Draw(f => f.Render(log));
        formStage.WithMotion(MotionPolicy.None).Draw(f => f.Center(form));
        cacheStage.Draw(f => f.Render(artwork));
        gridStage.RenderAt(120, 40, TimeSpan.Zero);
        cacheStage.RenderAt(120, 40, TimeSpan.Zero);
    }
    [Benchmark] public Canvas LargeForm() => formStage.RenderAt(120, 40, TimeSpan.Zero);
    [Benchmark] public Canvas GridScroll() { grid.Row = ++iteration % grid.Count; return gridStage.RenderAt(120, 40, TimeSpan.Zero); }
    [Benchmark] public int MouseToBytes() => writer.RenderUtf8(gridStage.RenderAt(120, 40, TimeSpan.Zero, moves)).Length;
    [Benchmark] public Canvas Tail() { log.Append("INFO: processing"); return logStage.RenderAt(120, 40, TimeSpan.Zero); }
    [Benchmark] public Canvas Cached() => cacheStage.RenderAt(120, 40, TimeSpan.Zero);
    [Benchmark] public Canvas DirtyCell() { artwork.Invalidate(new(15, 7, 1, 1)); return Cached(); }
    [Benchmark] public Canvas DirtyFull() { artwork.Invalidate(); return Cached(); }
}
