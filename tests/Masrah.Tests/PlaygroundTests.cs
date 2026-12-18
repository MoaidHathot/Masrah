using Masrah.Playground;
using Masrah.Testing;

namespace Masrah.Tests;

public class PlaygroundTests
{
    public static IEnumerable<object[]> Scenes()
    {
        foreach (var name in new[] { "soundings", "train", "plasma", "particles", "aquarium", "solar-system", "raytracing", "images", "dashboard", "widgets", "transitions", "forms", "station", "acre", "prism" })
        foreach (var (width, height) in new[] { (120, 40), (80, 24), (32, 12), (1, 1) })
            yield return [name, width, height];
    }

    [Theory]
    [MemberData(nameof(Scenes))]
    public void EveryExhibitCanRenderAndResizeInAscii(string scene, int width, int height)
    {
        var app = new Gallery().Create(Options.Parse([scene, "--ascii"]));
        var live = StageTest.Create(app).WithSize(width, height);
        live.Advance(1800.Milliseconds());
        Assert.All(live.Canvas.Cells, cell => Assert.InRange((int)cell.Glyph, 32, 126));
        live.WithSize(100, 30).Advance(1.Seconds());
        Assert.Equal(3000, live.Canvas.Cells.Length);
        live.Key(ConsoleKey.F2);
        live.ExpectVisible(".cs");
    }

    [Fact]
    public void TrainIsDeterministicMovesAndThenGoesIdle()
    {
        static StageTest Create() => StageTest.Create(new Gallery().Create(Options.Parse(["train"]))).WithSize(120, 40);
        var a = Create();
        var b = Create();
        a.Render();
        a.Advance(1.Seconds()); b.Advance(1.Seconds());
        Assert.Equal(a.Canvas.Cells, b.Canvas.Cells);
        Assert.InRange(a.Stats.ChangedCells, 1, a.Canvas.Cells.Length - 1);
        a.Key(ConsoleKey.Spacebar);
        a.Advance(2.Seconds());
        Assert.Equal(0, a.Stats.BytesWritten);
        a.Key(ConsoleKey.N);
        Assert.NotEqual(a.Canvas.Cells, b.Canvas.Cells);
    }

    [Fact]
    public void FilmPausesOnlyTheAnimatedSceneForTheZeroByteDemonstration()
    {
        var stage = new Gallery(true).Create(Options.Parse(["train", "--film"]));
        var run = StageTest.Create(stage);
        run.Advance(8.Seconds());
        run.ExpectVisible("SPOTLIGHT");
        run.Advance(2200.Milliseconds());
        run.Advance(800.Milliseconds());
        Assert.Equal(0, stage.Diagnostics.Scene.BytesWritten);
        run.Advance(2.Seconds());
        Assert.True(stage.Diagnostics.Scene.BytesWritten > 0);
        run.Advance(3.Seconds());
        Assert.DoesNotContain("SPOTLIGHT", run.Text);
    }
}
