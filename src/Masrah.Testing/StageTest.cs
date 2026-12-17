namespace Masrah.Testing;

/// <summary>Drives the production stage and UTF-8 writer without a console or real delays.</summary>
public sealed class StageTest
{
    private int width = 100, height = 30;
    private TimeSpan time;
    private Canvas? last;
    private StageTest(Stage stage) => Stage = stage;
    public Stage Stage { get; }
    public AnsiWriter Writer { get; } = new();
    public Canvas Canvas => last ?? Render();
    public string Text => Canvas.ToPlainText();
    public string Output { get; private set; } = "";
    public RenderStats Stats => Writer.Stats;
    public static StageTest Create(Stage stage) => new(stage);
    public static StageTest Create(Action<Frame> draw) => new(Stage.Create().Draw(draw));
    public static StageTest Create<T>() where T : Scene, new() => new(Stage.Create().AddScene<T>());
    public StageTest WithSize(int columns, int rows) { width = columns; height = rows; last = null; return this; }
    public StageTest WithTheme(Theme theme) { Stage.WithTheme(theme); last = null; return this; }
    public bool NativeImages { get; set; }

    public Canvas Render(params InputEvent[] input)
    {
        if (last is null && input.Length > 0) Render();
        last = Stage.RenderAt(width, height, time, input, NativeImages);
        Output = Writer.Render(last);
        return last;
    }
    public void Advance(TimeSpan delta) { time += delta; Render(); }
    public void Key(ConsoleKey key, char ch = '\0', ConsoleModifiers modifiers = 0) => Render(new KeyInput(key, ch, modifiers));
    public void Paste(string value) => Render(new PasteInput(value));
    public void Click(string id, int? index = null)
    {
        var hit = Canvas.Hotspots.LastOrDefault(h => h.Id == id && (index is null || h.Index == index));
        if (hit.Area.IsEmpty) throw new InvalidOperationException($"No visible hit region: {id}[{index}].");
        Render(new MouseInput(MouseKind.Press, 0, hit.Area.X + hit.Area.Width / 2, hit.Area.Y + hit.Area.Height / 2));
        if (Stage.NeedsRedraw && !Stage.QuitRequested) Render();
    }
    public void Fill(string id, string value)
    {
        Click(id);
        Render(new KeyInput(ConsoleKey.End), new KeyInput(ConsoleKey.U, '\x15', ConsoleModifiers.Control), new PasteInput(value));
    }
    public void ExpectScene<T>() where T : Scene
    {
        _ = Canvas;
        if (Stage.CurrentScene is not T) throw new InvalidOperationException($"Expected {typeof(T).Name}; got {Stage.CurrentScene?.GetType().Name}.");
    }
    public void ExpectVisible(string value)
    {
        if (!Text.Contains(value, StringComparison.Ordinal)) throw new InvalidOperationException($"Missing {value}:\n{Text}");
    }
}
