using Masrah.Examples;
using Masrah.Playground;
using Masrah.Testing;

namespace Masrah.Tests;

public class WorkshopTests
{
    [Fact]
    public void CodesRoundTripEveryOpticAndBoundUserSuppliedSearch()
    {
        for (var i = 1; i <= RelayBoard.LevelCount; i++)
        {
            var preset = new RelayBoard(i);
            var imported = RelayBoard.Import(preset.Share());
            Assert.Equal(preset.Par, imported.Par);
            Assert.Equal(preset.Share(), imported.Share());
            for (var j = 0; j < imported.Par; j++) imported.Turn(imported.Hint());
            Assert.True(imported.Solved);
        }
        Assert.Throws<FormatException>(() => RelayBoard.Import("PR1:" + new string('/', 54)));
        Assert.False(RelayBoard.Import("PR1:" + new string('.', 54)).Solvable);
    }
    [Fact]
    public void StrokeUndoesAsAUnitAndTestRunLeavesOriginalAlone()
    {
        var app = StageTest.Create(new Gallery().Create(Options.Parse(["workshop"]))).WithSize(120, 40);
        app.Render();
        var view = Assert.IsType<PrismWorkshop>(app.Stage.CurrentScene);
        var original = view.Code;
        var tiles = app.Canvas.Hotspots.Where(x => x.Id == "workshop" && x.Index < 54).ToArray();
        app.Drag(tiles[0].Area.X, tiles[0].Area.Y, tiles[1].Area.X, tiles[1].Area.Y);
        Assert.NotEqual(original, view.Code);
        app.Type("u");
        Assert.Equal(original, view.Code);
        app.Type("th ");
        Assert.True(view.Board.Solved);
        app.Type("t");
        Assert.Equal(original, view.Code);
        app.Paste("bad");
        Assert.Equal(original, view.Code);
    }
}
