using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using Masrah;
using Masrah.Examples;

BenchmarkSwitcher.FromAssembly(typeof(RenderBenchmarks).Assembly).Run(args);

[MemoryDiagnoser]
public class RenderBenchmarks
{
    private readonly Stage app = Stage.Create().AddScene<City>();
    private readonly AnsiWriter writer = new();
    private readonly Canvas grid = new(120, 40);
    private int ticks;

    [GlobalSetup]
    public void WarmUp()
    {
        for (var i = 0; i < grid.Width; i++)
            grid.Set(i, 0, 'A', Themes.Aurora.Spectrum(i / 120.0));
        writer.RenderUtf8(grid);
    }

    [Benchmark] public int Idle() => writer.RenderUtf8(grid).Length;

    [Benchmark]
    public int SingleCell()
    {
        grid.Set(15, 4, ticks++ % 2 == 0 ? 'a' : 'b', Rgb.White);
        return writer.RenderUtf8(grid).Length;
    }

    [Benchmark]
    public int Repaint()
    {
        writer.Invalidate();
        return writer.RenderUtf8(grid).Length;
    }

    [Benchmark]
    public int NightTrain()
    {
        var scene = app.RenderAt(120, 40, TimeSpan.FromSeconds(ticks++ / 30d));
        return writer.RenderUtf8(scene).Length;
    }
}
