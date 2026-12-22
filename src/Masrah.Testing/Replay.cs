using System.Text.Json;

namespace Masrah.Testing;

/// <summary>Explicitly opt in. Only input, frame geometry, timing and caller-supplied markers are recorded.
/// No framebuffer, arbitrary posted objects or sensitive editor payloads are serialized.</summary>
public sealed class Replay : IFrameObserver
{
    public sealed record Entry(string Kind, int Code = 0, int Scalar = 0, ConsoleModifiers Modifiers = 0,
        int X = 0, int Y = 0, string? Text = null)
    {
        public KeyEventKind EventKind { get; init; }
        public double WheelSteps { get; init; } = 1;
        public double Timestamp { get; init; }
    }
    public sealed record Step(int Width, int Height, long Ticks, bool NativeImages, bool Snapshot, List<Entry> Events);
    public int Version { get; init; } = 1;
    public int Seed { get; init; }
    public List<Step> Steps { get; init; } = [];
    public bool RedactText { get; init; } = true;
    public void BeginFrame(int width, int height, TimeSpan elapsed, bool nativeImages, bool snapshot)
        => Steps.Add(new(width, height, elapsed.Ticks, nativeImages, snapshot, []));
    public void Mark(string value) => Steps[^1].Events.Add(new("mark", Text: value));
    public void Input(InputEvent? input)
    {
        Steps[^1].Events.Add(input switch
        {
            MouseInput m => new("mouse", (int)m.Kind, m.Button, m.Modifiers, m.X, m.Y) { WheelSteps = m.Steps, Timestamp = m.Timestamp },
            KeyInput k when !RedactText || !k.IsText && k.Char < ' ' && k.CodePoint == 0 && k.AssociatedText == null =>
                k.Enhanced ? new("extended", (int)k.Key, k.Char, k.Modifiers, k.CodePoint, (int)k.Flags, k.AssociatedText ?? "") { EventKind = k.Kind }
                : new("key", (int)k.Key, k.Char, k.Modifiers),
            PasteInput p when !RedactText => new("paste", Text: p.Text),
            _ => new("redacted")
        });
    }
    public void Save(Stream stream) => JsonSerializer.Serialize(stream, this);
    public static Replay Load(Stream stream) => JsonSerializer.Deserialize<Replay>(stream) is { Version: 1 } replay
        ? replay : throw new InvalidDataException("Unknown replay format.");
    public void Play(StageTest test, Func<InputEvent?>? substitute = null, Action<string>? marker = null)
    {
        if (test.Stage.Observer != null) throw new InvalidOperationException("Detach the recording before replay.");
        foreach (var step in Steps)
        {
            if (step.Width is < 1 or > 4096 || step.Height is < 1 or > 2048 || (long)step.Width * step.Height > 1000000)
                throw new InvalidDataException("Invalid viewport in replay.");
            var events = new List<InputEvent>();
            foreach (var e in step.Events)
            {
                if (e.Kind == "mark") { marker?.Invoke(e.Text ?? ""); continue; }
                InputEvent? input = e.Kind switch
                {
                    "mouse" => new MouseInput((MouseKind)e.Code, e.Scalar, e.X, e.Y, e.Modifiers) { Steps = e.WheelSteps, Timestamp = e.Timestamp },
                    "key" => new KeyInput((ConsoleKey)e.Code, checked((char)e.Scalar), e.Modifiers),
                    "extended" => new KeyInput((ConsoleKey)e.Code, checked((char)e.Scalar), e.Modifiers)
                    { Enhanced = true, CodePoint = e.X, Flags = (KeyFlags)e.Y, Kind = e.EventKind, AssociatedText = string.IsNullOrEmpty(e.Text) ? null : e.Text },
                    "paste" => new PasteInput(e.Text ?? ""),
                    "redacted" => substitute?.Invoke(),
                    _ => throw new InvalidDataException("Unexpected replay event.")
                };
                if (input != null) events.Add(input);
            }
            test.PlayFrame(step, events);
        }
    }
}
