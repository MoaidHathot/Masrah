using Masrah.Elm;
using Masrah.Testing;

namespace Masrah.Tests;

public class ModelTests
{
    private sealed record Change(int Value);
    private static Application<int, Change> Counter(int factor = 1) => Application.Create<int, Change>(0)
        .WithHistory().Update((m, msg) => msg.Value == 99 ? throw new ArgumentException("bad update") : m + msg.Value * factor)
        .View((f, m, dispatch) => f.Center(Text.Create($"Total: {m}")));

    [Fact]
    public void EffectsBecomeRecordedMessagesAndAreNotIssuedByVerification()
    {
        var starts = 0;
        var trace = new ModelTrace().Register<Change>("change");
        Application<int, Change> Create() => Counter().Effect((model, msg, send, token) =>
        {
            starts++;
            if (msg.Value == 2) send(new Change(3));
            return Task.CompletedTask;
        });
        var app = Create().Record(trace);
        var ui = StageTest.Create(app.CreateStage());
        ui.Render();
        app.Dispatch(new Change(2)); ui.Render();
        Assert.Equal(5, app.Model);
        app.Undo(); ui.Render(); Assert.Equal(2, app.Model);
        app.Redo(); ui.WithSize(60, 20).Render();
        app.Dispatch(new Change(99)); ui.Render();
        using var file = new MemoryStream();
        trace.Save(file); file.Position = 0;
        var loaded = ModelTrace.Load(file).Register<Change>("change");
        var report = loaded.Verify(Create);
        report.ExpectSuccess();
        Assert.True(report.CrashReproduced);
        Assert.Equal(2, starts);
        Assert.Equal(2, loaded.Verify(() => Counter(2)).FirstDifference!.Step);
        var data = file.ToArray(); data[^1] ^= 1;
        Assert.Throws<InvalidDataException>(() => ModelTrace.Load(new MemoryStream(data)));
    }

    [Fact]
    public void UnknownMessagesCannotSilentlyDisappearAndOrdinaryInputIsPrivateByDefault()
    {
        var trace = new ModelTrace();
        var app = Counter().Record(trace);
        var ui = StageTest.Create(app.CreateStage());
        var inputs = new Replay(); ui.Stage.Observer = inputs;
        app.Dispatch(new(42)); ui.Type("classified"); ui.Paste("other");
        Assert.Throws<InvalidDataException>(() => trace.Verify(() => Counter()));
        Assert.All(inputs.Steps.SelectMany(s => s.Events), e => Assert.Equal("redacted", e.Kind));
    }
}
