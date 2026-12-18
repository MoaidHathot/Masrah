using Masrah.Playground;
using Masrah.Testing;

namespace Masrah.Tests;

public class ShowcaseTests
{
    [Fact]
    public void StudioPicksWithoutMovingAndSupportsRenameDuplicateRetimeAndHelp()
    {
        var app = Play("studio");
        app.Render();
        var studio = Assert.IsType<MasrahStudio>(app.Stage.CurrentScene);
        var original = studio.Clip.Save();
        app.ClickAt(45, 13);
        Assert.Equal(0, studio.Selected);
        Assert.Equal(original, studio.Clip.Save());
        app.Click("edit-duplicate");
        app.Type("r");
        app.Paste("Echo");
        app.Enter();
        app.Type("e");
        var echo = studio.Clip.Layers[^1];
        Assert.Equal("Echo", echo.Name);
        Assert.Equal(Masrah.Creative.KeyCurve.Linear, echo.Curve);
        app.Drag(2, 34, 25, 34);
        Assert.Contains(24, echo.Keys.Keys);
        Assert.DoesNotContain(0, echo.Keys.Keys);
        app.Type("h");
        app.ExpectVisible("QUICK START");
        app.Key(ConsoleKey.Escape);
        app.Type("n");
        app.ExpectVisible("Corona");
        app.Key(ConsoleKey.Z, modifiers: ConsoleModifiers.Control);
        Assert.Equal("Echo", studio.Clip.Layers[^1].Name);
    }
    private static StageTest Play(string name) => StageTest.Create(new Gallery().Create(Options.Parse([name]))).WithSize(120, 40);

    [Fact]
    public void LightingCommandsRemapAcrossKeyboardPaletteAndButton()
    {
        var app = Play("lumina");
        app.Type("bj");
        var console = Assert.IsType<Lumina>(app.Stage.CurrentScene);
        app.Type("b");
        Assert.Equal(1, console.Fired);
        app.Type("k");
        app.Click("fire-button");
        app.Key(ConsoleKey.F3);
        app.Type("brst");
        app.Enter();
        Assert.Equal(4, console.Fired);
        app.Type("gx");
        app.Tab();
        app.Enter();
        app.Type("k");
        Assert.Equal(4, console.Fired);
        app.Type("gf");
        Assert.Equal(6, console.Fired);
    }
    [Fact]
    public void TicketRequiresGuestAndCanBeIssuedInCompactMode()
    {
        var app = Play("atelier");
        app.Fill("guest", "");
        app.Key(ConsoleKey.F4);
        app.ExpectVisible("Add a guest");
        app.Type("Ada");
        app.Key(ConsoleKey.F4);
        app.Key(ConsoleKey.F4);
        var scene = Assert.IsType<Atelier>(app.Stage.CurrentScene);
        Assert.Equal(2, scene.Page);
        app.WithSize(60, 25).Key(ConsoleKey.F3);
        app.Tab();
        app.Enter();
        Assert.Equal(1, scene.Issued);
    }
    [Fact]
    public void ReflowPreservesDispatchAndFilteredSelection()
    {
        var app = Play("skyport");
        app.Key(ConsoleKey.F4);
        app.Key(ConsoleKey.F5);
        var scene = Assert.IsType<Skyport>(app.Stage.CurrentScene);
        Assert.Equal(9999, scene.VisibleCount);
        Assert.Equal(1, scene.Current);
        app.WithSize(65, 19).Key(ConsoleKey.F7);
        app.ExpectVisible("RADAR");
        app.WithSize(120, 40).Render();
        Assert.Equal(1, scene.Current);
        Assert.Equal(1, scene.Dispatched);
    }
}
