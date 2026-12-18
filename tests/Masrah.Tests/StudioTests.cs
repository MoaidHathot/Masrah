using Masrah.Playground;
using Masrah.Testing;

namespace Masrah.Tests;

public class StudioTests
{
    [Fact]
    public void HandbookRestoresSearchAndSamplerFreezesWithoutQueueingWork()
    {
        var archive = StageTest.Create<Archive>().WithSize(56, 24);
        archive.Enter();
        archive.ExpectVisible("READER");
        archive.Key(ConsoleKey.F3);
        archive.ExpectFocused("query");
        var live = StageTest.Create<Backstage>();
        live.Render();
        live.Type("p");
        live.Advance(10.Seconds());
        var current = Assert.IsType<Backstage>(live.Stage.CurrentScene);
        Assert.Equal(1, current.Samples);
        live.Type("p");
        Assert.Equal(2, current.Samples);
    }

    [Fact]
    public void DispatchAndCityRespondToDecisionsAndPixelStrokesCanBeUndone()
    {
        var train = StageTest.Create<Switchyard>();
        train.Type("2nnnnnnnn");
        train.ExpectVisible("ARRIVED 1");
        var city = StageTest.Create<CircuitCity>();
        city.Type("3 ");
        city.ExpectVisible("Population 12/40");
        city.Advance(3.Seconds());
        city.ExpectVisible("$37");
        var sprite = StageTest.Create<Workbench>();
        sprite.Render();
        var sheet = sprite.Canvas.Hotspots.Single(h => h.Id == "sheet").Area;
        sprite.Drag(sheet.X, sheet.Y, sheet.Right - 1, sheet.Y);
        var view = Assert.IsType<Workbench>(sprite.Stage.CurrentScene);
        Assert.Equal(Rgb.Cyan, view.Sample(10, 0));
        sprite.Type("u");
        Assert.Null(view.Sample(10, 0));
    }
    [Fact]
    public void NewEnginesRespondToLiveInput()
    {
        var flight = StageTest.Create<FlightDeck>();
        flight.Type("w");
        flight.ExpectVisible("75 KT");
        var galaxy = StageTest.Create<Observatory>();
        galaxy.Wheel(50, 15, false);
        galaxy.ExpectVisible("1.4x");
        galaxy.Type("n");
        galaxy.ExpectVisible("M-0001");
        var audio = StageTest.Create<Afterglow>();
        audio.Type("2");
        audio.Key(ConsoleKey.UpArrow);
        audio.ExpectVisible("115 BPM    Square");
    }

    [Fact]
    public void EditorAddsDragsScrubsAndUndoesAWholeStroke()
    {
        var app = StageTest.Create(new Gallery().Create(Options.Parse(["studio"]))).WithSize(120, 40);
        app.Render();
        var scene = Assert.IsType<MasrahStudio>(app.Stage.CurrentScene);
        var initial = scene.Clip.Layers.Count;
        app.Type("a");
        Assert.Equal(initial + 1, scene.Clip.Layers.Count);
        var before = scene.Clip.Save();
        // Pick the newly created star at the center, not the sun behind it.
        app.Drag(54, 18, 59, 17);
        Assert.Equal(initial, scene.Selected);
        Assert.NotEqual(before, scene.Clip.Save());
        app.Key(ConsoleKey.Z, modifiers: ConsoleModifiers.Control);
        Assert.Equal(before, scene.Clip.Save());
        app.Key(ConsoleKey.Y, modifiers: ConsoleModifiers.Control);
        Assert.NotEqual(before, scene.Clip.Save());
        app.Drag(2, 34, 60, 34);
        Assert.InRange(scene.Tick, 59, 62);
        app.Type("k");
        Assert.Contains(scene.Tick, scene.Clip.Layers[^1].Keys.Keys);
        app.Key(ConsoleKey.F6);
        app.ExpectVisible("Existing: open JSON");
        var whilePrompting = scene.Clip.Save();
        app.Drag(45, 12, 50, 13);
        Assert.Equal(whilePrompting, scene.Clip.Save());
        app.Key(ConsoleKey.Escape);
        Assert.False(app.Stage.QuitRequested);
    }
}
