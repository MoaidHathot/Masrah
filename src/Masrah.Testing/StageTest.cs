namespace Masrah.Testing;

/// <summary>Drives the production stage and UTF-8 writer without a console or real delays.</summary>
public sealed partial class StageTest
{
    private int width = 100, height = 30;
    private TimeSpan time;
    private Canvas? last;
    private StageTest(Stage stage) => Stage = stage.Input.Semantics == null ? stage.WithSemantics() : stage;
    public SemanticTree Tree { get { _ = Canvas; return Stage.Input.Semantics!; } }
    public StageTest WithValues(bool enabled = true) { Stage.WithSemantics(enabled); last = null; return this; }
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

    internal void PlayFrame(Replay.Step step, IReadOnlyList<InputEvent> events)
    {
        (width, height, time, NativeImages) = (step.Width, step.Height, TimeSpan.FromTicks(step.Ticks), step.NativeImages);
        last = Stage.RenderAt(width, height, time, events, NativeImages, step.Snapshot);
        Output = Writer.Render(last);
    }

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
    public void Type(string text)
    {
        var keys = new InputEvent[text.Length];
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            var key = char.ToUpperInvariant(ch) switch
            {
                >= 'A' and <= 'Z' => ConsoleKey.A + (char.ToUpperInvariant(ch) - 'A'),
                >= '0' and <= '9' => ConsoleKey.D0 + (ch - '0'),
                ' ' => ConsoleKey.Spacebar,
                '\t' => ConsoleKey.Tab,
                '\r' or '\n' => ConsoleKey.Enter,
                _ => ConsoleKey.None
            };
            keys[i] = new KeyInput(key, ch);
        }
        Render(keys);
    }
    public void Tab(bool reverse = false) => Key(ConsoleKey.Tab, '\t', reverse ? ConsoleModifiers.Shift : 0);
    public void Enter() => Key(ConsoleKey.Enter, '\r');
    public void Hover(int x, int y) => Render(new MouseInput(MouseKind.Move, 3, x, y));
    public void Drag(int x, int y, int toX, int toY)
    {
        Render(new MouseInput(MouseKind.Press, 0, x, y));
        Render(new MouseInput(MouseKind.Move, 0, toX, toY));
        Render(new MouseInput(MouseKind.Release, 0, toX, toY));
    }
    public void Wheel(int x, int y, bool down = true) => Render(new MouseInput(down ? MouseKind.WheelDown : MouseKind.WheelUp, 0, x, y));
    public void ClickAt(int x, int y)
    {
        Render(new MouseInput(MouseKind.Press, 0, x, y));
        if (Stage.NeedsRedraw && !Stage.QuitRequested) Render();
    }
    public void ExpectFocused(string id)
    {
        _ = Canvas;
        if (Stage.Input.Focused != id) throw new InvalidOperationException($"Expected focus '{id}', got '{Stage.Input.Focused}'.");
    }
    public void Click(string id, int? index = null)
    {
        var hit = Canvas.Hotspots.LastOrDefault(h => h.Id == id && (index is null || h.Index == index));
        if (hit.Area.IsEmpty) throw new InvalidOperationException($"No visible hit region: {id}[{index}].");
        ClickAt(hit.Area.X + hit.Area.Width / 2, hit.Area.Y + hit.Area.Height / 2);
    }
    public void Fill(string id, string value)
    {
        Click(id);
        Render(new KeyInput(ConsoleKey.A, '\x01', ConsoleModifiers.Control), new KeyInput(ConsoleKey.Delete), new PasteInput(value));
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
