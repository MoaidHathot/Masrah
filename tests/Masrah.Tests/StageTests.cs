using Masrah.Testing;

namespace Masrah.Tests;

public class StageTests
{
    private sealed class Editor : Scene
    {
        private readonly TextField field = new();
        public override void Draw(Frame f)
        {
            f.Field("name", f.Bounds.Row(0, 4), field, "Name");
            if (f.Button("go", f.Bounds.Row(6, 3), "Next"))
            {
                Stage.Post(field.Text);
                NavigateTo<Confirm>();
            }
        }
    }
    private sealed class Confirm : Scene
    {
        private string name = "";
        public override void OnMessage(object message) => name = (string)message;
        public override void Draw(Frame f) => f.Text(f.Bounds, $"Hello {name}");
    }

    [Fact]
    public void HeadlessInputUsesRealFocusRoutingAndSceneMessages()
    {
        var stage = Stage.Create().AddScene(new Editor()).AddScene(new Confirm());
        var test = StageTest.Create(stage).WithSize(60, 16);
        test.Fill("name", "Ada");
        test.Click("go");
        test.ExpectScene<Confirm>();
        test.ExpectVisible("Hello Ada");
        test.Render();
        Assert.Equal(0, test.Stats.BytesWritten);
        Assert.Equal(0, test.Stats.ChangedCells);
    }

    [Fact]
    public void TextFieldsConsumeLettersWithoutTriggeringTheInspector()
    {
        var test = StageTest.Create(Stage.Create().EnableDiagnostics().AddScene(new Editor()));
        test.Key(ConsoleKey.X, 'x');
        test.Key(ConsoleKey.F, 'f');
        test.ExpectVisible("xf");
        Assert.False(test.Stage.Diagnostics.XRay);
        Assert.False(test.Stage.Diagnostics.ShowStats);
    }

    [Fact]
    public async Task ConcurrentProducersInvalidateAndDeliverMessagesExactlyOnce()
    {
        var seen = new List<int>();
        var app = Stage.Create().Draw(f => seen.AddRange(f.Messages.Cast<int>()));
        var harness = StageTest.Create(app);
        harness.Render();
        await Task.WhenAll(Enumerable.Range(0, 500).Select(i => Task.Run(() => app.Post(i))));
        Assert.True(app.NeedsRedraw);
        harness.Render();
        Assert.True(app.NeedsRedraw);
        harness.Render();
        Assert.False(app.NeedsRedraw);
        Assert.Equal(Enumerable.Range(0, 500), seen.Order());
    }

    [Fact]
    public void FrameTimeFreezesWhileMessagesAndElapsedTimeKeepMoving()
    {
        var ticks = new List<(TimeSpan, TimeSpan)>();
        var app = StageTest.Create(f => ticks.Add((f.Time, f.Elapsed)));
        app.Advance(2.Seconds());
        app.Stage.Paused = true;
        app.Advance(21.Seconds());
        app.Stage.Paused = false;
        app.Stage.Speed = 2;
        app.Advance(1.Seconds());
        Assert.Equal((2.Seconds(), 2.Seconds()), ticks[0]);
        Assert.Equal((2.Seconds(), 23.Seconds()), ticks[1]);
        Assert.Equal((4.Seconds(), 24.Seconds()), ticks[2]);
    }

    [Fact]
    public void TimelineCanSeekParallelAndPingPongTracks()
    {
        var motion = Animate.From(10).To(20).Over(2.Seconds());
        var score = Timeline.Create().Then("x", motion).Together("y", motion.PingPong()).Then("z", motion);
        Assert.Equal(6, score.Duration);
        Assert.Equal(20, score.Sample("x", 3));
        Assert.Equal(15, score.Sample("y", 3));
        Assert.Equal(10, score.Sample("z", 3));
        Assert.Equal(15, score.Sample("z", 5));
        Assert.Equal(15, motion.PingPong().Forever().At(11));
        var spring = new Spring { Target = 0.75 };
        for (var i = 0; i < 300; i++) spring.Step(1.0 / 60);
        Assert.True(spring.Settled);
        Assert.Equal(0.75, spring.Position);
    }

    [Fact]
    public void LayerTransparencyAndCacheInvalidationSurviveResize()
    {
        var draws = 0;
        var app = StageTest.Create(frame =>
        {
            frame.Canvas.Text(0, 0, "TEST", Rgb.White);
            if (frame.Input.Pressed(ConsoleKey.I)) frame.InvalidateLayer("label");
            frame.Layer("label", c => { draws++; c.Set(1, 0, 'O', Rgb.Cyan); }, cached: true);
        });
        app.Render(); app.Render();
        app.ExpectVisible("TOST");
        Assert.Equal(1, draws);
        app.Key(ConsoleKey.I);
        Assert.Equal(2, draws);
        app.WithSize(80, 24).Render();
        Assert.Equal(3, draws);
    }

    [Fact]
    public void ReducedMotionSkipsCurtainsAndShowsTheDestinationImmediately()
    {
        var stage = Stage.Create().WithDisplay(new(NoMotion: true)).AddScene(new Editor()).AddScene(new Confirm());
        var run = StageTest.Create(stage);
        run.Render();
        stage.NavigateTo<Confirm>(Transitions.Curtains(2.Seconds(), "middle"));
        run.Render();
        run.ExpectVisible("Hello");
        run.ExpectScene<Confirm>();
    }

    [Fact]
    public void TransitionsComposeAndAbandonOldSurfacesOnResize()
    {
        var stage = Stage.Create().AddScene(new Editor()).AddScene(new Confirm());
        var run = StageTest.Create(stage);
        run.Render();
        stage.NavigateTo<Confirm>(Transitions.Curtains(2.Seconds(), "CUT", "intermission"));
        run.Render();
        run.Advance(900.Milliseconds());
        run.ExpectVisible("intermission");
        run.WithSize(70, 20).Render();
        run.ExpectVisible("Hello");
        Assert.DoesNotContain("intermission", run.Text);
    }

    [Fact]
    public void SpotlightMeasuresSceneBytesRatherThanItsOwnOverlay()
    {
        var c = new Canvas(100, 30);
        var direct = new AnsiWriter();
        var app = Stage.Create().EnableDiagnostics().Draw(f => f.Canvas.Blit(c));
        var harness = StageTest.Create(app);
        direct.RenderUtf8(c);
        harness.Render();
        harness.Key(ConsoleKey.X);
        harness.Advance(1.Seconds());
        c.Set(65, 20, '★', Rgb.Cyan);
        harness.Render();
        harness.ExpectVisible("SPOTLIGHT");
        Assert.Equal(direct.RenderUtf8(c).Length, app.Diagnostics.Scene.BytesWritten);
        Assert.Equal(new AnsiWriter().RenderUtf8(c).Length, app.Diagnostics.FullRepaintBytes);
        Assert.Equal(1, app.Diagnostics.Scene.ChangedCells);
        Assert.True(app.Diagnostics.Damage[20 * 100 + 65]);
        harness.Render();
        Assert.Equal(0, app.Diagnostics.Scene.BytesWritten);
        Assert.Equal(1, app.Diagnostics.Savings);
    }
}
