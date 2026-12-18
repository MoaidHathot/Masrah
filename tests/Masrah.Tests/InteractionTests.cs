using Masrah.Testing;

namespace Masrah.Tests;

public class InteractionTests
{
    private sealed class Page : Scene
    {
        public override void Draw(Frame f) { f.Control("a", f.Bounds.Row(0)); f.Control("b", f.Bounds.Row(1)); }
    }
    private sealed class Editor : Scene { public override void Draw(Frame f) => f.Text(f.Bounds, "edit"); }

    [Fact]
    public async Task HistoryRestoresFocusGuardsAndReturnsTypedResults()
    {
        var stage = Stage.Create().AddScene<Page>().AddScene<Editor>();
        var app = StageTest.Create(stage);
        app.Tab();
        var result = stage.PushAsync<Editor, int>();
        app.Render();
        stage.CanLeave = () => false;
        app.Key(ConsoleKey.Escape);
        app.ExpectScene<Editor>();
        Assert.False(result.IsCompleted);
        stage.CanLeave = null;
        Assert.True(stage.Return(12));
        Assert.Equal(12, await result);
        app.Render();
        app.ExpectFocused("b");
        Assert.True(stage.Push<Editor>());
        app.Render();
        app.Key(ConsoleKey.Escape);
        app.ExpectScene<Page>();
        Assert.True(stage.Forward());
        app.Render();
        app.ExpectScene<Editor>();
    }

    [Fact]
    public void CommandsSharePredicatesChordsAndFuzzyPaletteWithoutStealingText()
    {
        var runs = 0;
        var allowed = false;
        var save = Command.Create("save", "Save document", () => runs++).When(() => allowed).Shortcut("Ctrl+K S");
        var map = new CommandMap(save);
        var palette = map.Palette("palette");
        var field = new TextField();
        var app = StageTest.Create(f =>
        {
            f.UseCommands(map);
            f.Button("btn", f.Bounds.Row(0, 3), save);
            f.Field("edit", f.Bounds.Row(5, 4), field, "edit");
            f.Center(palette);
        });
        app.Render();
        Assert.False(save.TryExecute());
        allowed = true;
        app.Render();
        app.Click("btn");
        app.Render(new KeyInput(ConsoleKey.K, Modifiers: ConsoleModifiers.Control), new KeyInput(ConsoleKey.S));
        Assert.Equal(2, runs);
        save.Shortcut("S");
        app.Tab();
        app.Type("s");
        Assert.Equal("s", field.Text);
        palette.Open();
        app.Render();
        app.Type("svdc");
        app.Enter();
        Assert.Equal(3, runs);
        app.ExpectFocused("edit");
    }

    [Fact]
    public async Task OutOfOrderProducerCannotOverwriteRetryOrPublishAfterSceneExit()
    {
        var old = new TaskCompletionSource<int>();
        var calls = 0;
        using var job = new Operation<int, int>((value, progress, _) =>
        {
            progress.Report(.4);
            if (value == 0) return old.Task;
            if (calls++ == 0) throw new InvalidOperationException("retry");
            return Task.FromResult(value);
        });
        var pending = job.Start(0);
        Assert.Equal(.4, job.Progress);
        await job.Start(4);
        Assert.NotNull(job.Error);
        await job.Retry();
        old.SetResult(88);
        await pending;
        Assert.Equal(4, job.Result);
        var gate = new TaskCompletionSource<int>();
        using var sceneJob = new Operation<int, int>((_, _, _) => gate.Task);
        using var scene = new CancellationTokenSource();
        var last = sceneJob.Start(0, scene.Token);
        scene.Cancel();
        Assert.True(sceneJob.State.Cancelled);
        gate.SetResult(123);
        await last;
        Assert.True(sceneJob.State.Cancelled);
    }

    [Fact]
    public void NestedModalsRestoreFocusEvenInOneInputBatch()
    {
        var one = new Dialog("one", "Parent", "Open?");
        var two = new Dialog("two", "Child", "Confirm?");
        var app = StageTest.Create(f =>
        {
            f.Control("initial", f.Bounds.Row(0));
            f.Control("invoker", f.Bounds.Row(1));
            f.Center(one);
            f.Center(two);
        });
        app.Tab();
        one.Open();
        app.Render();
        two.Open();
        app.Render();
        app.ExpectFocused("two");
        Assert.All(app.Canvas.Hotspots, h => Assert.Equal("two", h.Id));
        app.Render(new KeyInput(ConsoleKey.Escape), new KeyInput(ConsoleKey.Tab), new KeyInput(ConsoleKey.Enter));
        Assert.False(two.Result);
        Assert.True(one.Result);
        app.ExpectFocused("invoker");
        Assert.False(app.Stage.QuitRequested);
    }

    [Fact]
    public void ScopeContainsTabAndSpatialMovementAndReleasesDragAtActualDropTarget()
    {
        DragState drag = default;
        var app = StageTest.Create(f =>
        {
            using (f.Input.Scope("bench", trap: true, spatial: true))
            {
                drag = f.Draggable("left", new(0, 0, 5, 3));
                f.Control("right", new(6, 0, 5, 3));
            }
            f.Control("other", new(13, 0, 9, 3));
        });
        app.Key(ConsoleKey.RightArrow);
        app.ExpectFocused("right");
        app.Tab();
        app.ExpectFocused("left");
        app.Drag(1, 1, 15, 1);
        Assert.True(drag.Released);
        Assert.Equal("other", drag.DropTarget);
        Assert.Equal(15, drag.Selection.Width);
        Assert.Null(app.Stage.Input.PointerOwner);
        app.ClickAt(1, 1);
        Assert.False(drag.DoubleClicked);
        app.ClickAt(1, 1);
        Assert.True(drag.DoubleClicked);
    }
}
