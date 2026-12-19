using System.Text.Json;
using System.Security.Cryptography;

namespace Masrah.Elm;

public sealed record Divergence(int Step, string Expected, string Actual);
public sealed record Verification(int Frames, Divergence? FirstDifference, bool CrashReproduced)
{
    public bool Verified => FirstDifference == null;
    public void ExpectSuccess()
    {
        if (FirstDifference is { } d) throw new InvalidOperationException($"Diverged at step {d.Step}. Expected {d.Expected}; got {d.Actual}.");
    }
}

/// <summary>Record messages in reducer order, not tasks. Only explicitly registered payload types can be serialized.</summary>
public sealed class ModelTrace
{
    private sealed record Event(string Kind, string? Name = null, string? Json = null);
    private sealed record Step(int Width, int Height, long Ticks, bool Snapshot, Event[] Messages, string[] Nodes, string? Crash);
    private sealed record Codec(string Name, Type Type, Func<object, string> Encode);
    private readonly Dictionary<Type, Codec> writers = [];
    private readonly Dictionary<string, Codec> readers = new(StringComparer.Ordinal);
    private readonly List<Step> steps = [];
    private readonly List<Event> messages = [];
    private string? crash;
    public int Count => steps.Count;
    public ModelTrace Register<T>(string name, Func<T, T>? redact = null) where T : notnull
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (writers.ContainsKey(typeof(T)) || readers.ContainsKey(name)) throw new ArgumentException("Duplicate message registration.");
        var codec = new Codec(name, typeof(T), obj => JsonSerializer.Serialize(redact == null ? (T)obj : redact((T)obj)));
        writers.Add(typeof(T), codec); readers.Add(name, codec); return this;
    }
    internal void Message(object data)
    {
        if (writers.TryGetValue(data.GetType(), out var codec)) messages.Add(new("message", codec.Name, codec.Encode(data)));
        else messages.Add(new("unregistered", data.GetType().Name));
    }
    internal void Travel(bool back) => messages.Add(new(back ? "undo" : "redo"));
    internal void Crash(Exception error) => crash = error.GetType().FullName;
    internal void EndFrame(Frame f)
    {
        var nodes = f.Semantics!.Nodes.Where(n => n.Visible).Select(n => JsonSerializer.Serialize(new
        {
            n.Id,
            n.ParentId,
            n.Role,
            n.Bounds,
            n.State,
            n.Actions,
            Label = n.Is(SemanticState.Sensitive) ? "[protected]" : n.Label
        })).ToArray();
        steps.Add(new(f.Bounds.Width, f.Bounds.Height, f.Elapsed.Ticks, f.Snapshot, messages.ToArray(), nodes, crash));
        messages.Clear(); crash = null;
    }
    public void Save(Stream stream)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(steps);
        stream.Write("MASRAH-MODEL-1\n"u8); stream.Write(SHA256.HashData(body)); stream.Write(body);
    }
    public void Save(string path)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using var file = new FileStream(path, options); Save(file);
    }
    public static ModelTrace Load(Stream stream)
    {
        ReadOnlySpan<byte> header = "MASRAH-MODEL-1\n"u8;
        var head = new byte[header.Length + 32]; stream.ReadExactly(head);
        using var memory = new MemoryStream();
        var chunk = new byte[8192];
        while (stream.Read(chunk) is var n && n > 0)
        {
            if (memory.Length + n > 128 * 1024 * 1024) throw new InvalidDataException("Trace exceeds 128 MiB.");
            memory.Write(chunk, 0, n);
        }
        var bytes = memory.GetBuffer().AsSpan(0, checked((int)memory.Length));
        if (!header.SequenceEqual(head.AsSpan(0, header.Length)) || !SHA256.HashData(bytes).AsSpan().SequenceEqual(head.AsSpan(header.Length)))
            throw new InvalidDataException("Invalid or corrupted Masrah trace.");
        var trace = new ModelTrace();
        trace.steps.AddRange(JsonSerializer.Deserialize<Step[]>(bytes) ?? throw new InvalidDataException("Missing frames."));
        return trace;
    }
    public static ModelTrace Load(string path) { using var file = File.OpenRead(path); return Load(file); }

    public Verification Verify<TModel, TMessage>(Func<Application<TModel, TMessage>> create) where TMessage : notnull
    {
        var expectedCrash = false;
        var actual = new ModelTrace();
        var app = create().Record(actual);
        app.Replaying = true;
        var stage = app.CreateStage();
        try
        {
            for (var i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                if (step.Width <= 0 || step.Height <= 0 || (long)step.Width * step.Height > 1_000_000 || step.Messages.Length > 256)
                    throw new InvalidDataException("Invalid recorded frame.");
                foreach (var ev in step.Messages)
                {
                    if (ev.Kind == "undo") app.Undo();
                    else if (ev.Kind == "redo") app.Redo();
                    else if (ev.Kind == "message" && ev.Name != null && readers.TryGetValue(ev.Name, out var codec) &&
                        JsonSerializer.Deserialize(ev.Json!, codec.Type) is TMessage message) stage.Post(message);
                    else throw new InvalidDataException($"Cannot replay {ev.Name} at step {i + 1}. Register the message before recording and verification.");
                }
                stage.RenderAt(step.Width, step.Height, TimeSpan.FromTicks(step.Ticks), snapshot: step.Snapshot);
                var result = actual.steps[^1];
                if (step.Crash != result.Crash) return new(i + 1, new(i + 1, step.Crash ?? "no crash", result.Crash ?? "no crash"), false);
                expectedCrash |= step.Crash != null;
                for (var j = 0; j < Math.Max(step.Nodes.Length, result.Nodes.Length); j++)
                {
                    var a = step.Nodes.ElementAtOrDefault(j) ?? "<missing>";
                    var b = result.Nodes.ElementAtOrDefault(j) ?? "<missing>";
                    if (a != b) return new(i + 1, new(i + 1, a, b), expectedCrash);
                }
                actual.steps.Clear();
            }
            return new(steps.Count, null, expectedCrash);
        }
        finally { stage.EndSession(); }
    }
}
