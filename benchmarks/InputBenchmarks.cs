using BenchmarkDotNet.Attributes;
using Masrah;

[MemoryDiagnoser]
public class InputBenchmarks
{
    private readonly TextField url = new();
    private readonly TextField question = new();
    private readonly InputEvent[] edit = [new KeyInput(ConsoleKey.Backspace), new KeyInput(ConsoleKey.A, 'a')];
    private Stage stage = null!;

    [GlobalSetup]
    public void Setup()
    {
        url.Set("https://example.org/" + new string('a', 180));
        question.Set("What was the most interesting part?");
        stage = Stage.Create().Draw(f =>
        {
            f.Field("url", f.Bounds.Row(0, 4), url, "Video");
            f.Field("question", f.Bounds.Row(5, 4), question, "Question");
            f.Button("go", new Rect(2, 10, 24, 3), "Go watch it");
        });
        Redraw();
    }

    [Benchmark] public Canvas Redraw() => stage.RenderAt(80, 16, TimeSpan.Zero);
    [Benchmark] public Canvas Edit() => stage.RenderAt(80, 16, TimeSpan.Zero, edit);
}
