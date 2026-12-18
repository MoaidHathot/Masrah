using Masrah.Testing;
using Masrah.Workspaces;

namespace Masrah.Tests;

public class WorkflowTests
{
    private sealed class First : Scene { public override void Draw(Frame frame) => frame.Text(frame.Bounds, "first"); }
    private sealed class Second : Scene { public override void Draw(Frame frame) => frame.Text(frame.Bounds, "second"); }

    [Fact]
    public async Task ShortcutBusyFlagAndLifetimeFollowActualSceneRatherThanPalette()
    {
        var starts = 0;
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = Command.Async("sync", "Synchronize", async token =>
        {
            starts++;
            try { await Task.Delay(Timeout.Infinite, token); }
            finally { cancelled.TrySetResult(); }
        }).Shortcut("S");
        var map = new CommandMap(service);
        var factories = 0;
        var stage = Stage.Create().AddScene<First>().RegisterScene(() => { factories++; return new Second(); })
            .Overlay(f => { if (f.Input.ControlCount == 0) f.UseCommands(map); });
        var app = StageTest.Create(stage);
        app.Type("ss");
        Assert.True(service.Busy);
        Assert.Equal(1, starts);
        Assert.Equal(0, factories);
        stage.Push<Second>();
        app.Render();
        await cancelled.Task.WaitAsync(2.Seconds());
        Assert.False(service.Busy);
        stage.Back();
        app.Render();
        stage.Forward();
        app.Render();
        Assert.Equal(1, factories);
    }

    [Fact]
    public async Task FeedBackpressureResumesAfterDrainingAndKeepsEverySample()
    {
        static async IAsyncEnumerable<int> Events()
        {
            yield return 1;
            yield return 2;
            await Task.CompletedTask;
        }
        var wakes = 0;
        var results = new List<int>();
        var feed = new Feed<int>(1);
        var pump = feed.PumpAsync(Events(), () => Interlocked.Increment(ref wakes));
        Assert.False(pump.IsCompleted);
        Assert.Equal(1, feed.Drain(results.Add, limit: 1));
        await pump.WaitAsync(2.Seconds());
        Assert.Equal(1, feed.Drain(results.Add));
        Assert.Equal([1, 2], results);
        Assert.True(wakes >= 2);
    }

    [Fact]
    public void InspectorCanTabToClippedPropertiesAndBoundedStepsCannotSkipValidation()
    {
        var panel = new PropertyGrid();
        for (var i = 0; i < 25; i++) panel.Add(new Toggle($"flag{i}"));
        var app = StageTest.Create(f => f.Render(panel)).WithSize(40, 5);
        app.Tab(true);
        app.ExpectFocused("flag24");
        app.ExpectVisible("flag24");
        Assert.All(app.Canvas.Hotspots, hit => Assert.Equal(hit.Area, hit.Area.Intersect(app.Canvas.Bounds)));
        var ready = false;
        var stepper = new Stepper("next", Text.Create("Review"), Text.Create("Finish")) { CanMove = (_, _) => ready };
        var wizard = StageTest.Create(f => f.Render(stepper));
        wizard.Enter();
        wizard.ExpectVisible("Review");
        ready = true;
        wizard.Enter();
        wizard.ExpectVisible("Finish");
    }

    [Fact]
    public void MouseAndKeyboardRangeOrderingAndTagPasteAreStableAtTinySizes()
    {
        var range = new RangeSlider("span");
        var tags = new TagInput("tags");
        var app = StageTest.Create(f => { f.Widget(range, f.Bounds.Row(0)); f.Widget(tags, f.Bounds.Row(1)); });
        app.Drag(21, 0, 95, 0);
        Assert.Equal(range.Value.High, range.Value.Low);
        app.Key(ConsoleKey.PageDown);
        Assert.True(range.Value.Low < range.Value.High);
        app.Tab();
        app.Paste("apple, pear, Apple, mango");
        app.Key(ConsoleKey.Backspace);
        Assert.Equal(["apple", "pear"], tags.Value);
        app.WithSize(1, 2).Render();
        app.ExpectNoOverlappingControls();
    }

    [Fact]
    public void KeyboardRebindingAndTabOrderFavorLocalCommands()
    {
        var value = 0;
        var map = new CommandMap(Command.Create("global", "Global", () => value = 1).Shortcut("Z"),
            Command.Create("local", "Local", () => value = 2).Shortcut("Z").InGroup("edit"));
        var app = StageTest.Create(f =>
        {
            f.UseCommands(map);
            using (f.Input.Scope("nav", tabOrder: 0)) f.Control("nav", f.Bounds.Row(0));
            using (f.Input.Scope("end", tabOrder: 20)) f.Control("end", f.Bounds.Row(1));
            using (f.Input.Scope("edit", tabOrder: 10)) f.Control("edit", f.Bounds.Row(2));
        });
        app.Tab();
        app.ExpectFocused("edit");
        app.Type("z");
        Assert.Equal(2, value);
        map["local"].Shortcut("Q");
        app.Type("z");
        Assert.Equal(1, value);
        app.Tab();
        app.ExpectFocused("end");
    }
}
