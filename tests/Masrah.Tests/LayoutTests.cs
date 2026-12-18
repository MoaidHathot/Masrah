using Masrah.Testing;
using Masrah.Workspaces;

namespace Masrah.Tests;

public class LayoutTests
{
    [Fact]
    public void DockPreservesPreferredSizeAcrossCompactLayoutAndOutsideDrag()
    {
        var pane = new SplitPane("split", Edge.Left, 18, Text.Create("Side")) { Reserve = 10, HideBelow = 30 };
        Rect body = default;
        var dock = Dock.Create().Top(Text.Create("Menu")).Add(pane).Fill(new View(1, 1, (_, rect) => body = rect));
        var app = StageTest.Create(f => f.Render(dock)).WithSize(90, 24);
        app.Drag(18, 4, 30, 6);
        Assert.Equal(new Rect(31, 1, 59, 23), body);
        app.WithSize(20, 12).Render();
        Assert.Equal(0, body.X);
        app.WithSize(90, 24).Render();
        Assert.Equal(31, body.X);
        app.Enter();
        Assert.Equal(1, body.X);
        app.Enter();
        app.Key(ConsoleKey.LeftArrow);
        Assert.Equal(30, body.X);
    }

    [Fact]
    public void FlexRedistributesRoundingRemainderAndGridSpansGapsInRtl()
    {
        Rect a = default, b = default, c = default;
        var flex = new Flex { Wrap = false }.Add(new View(5, 1, (_, r) => a = r), max: 6).Add(new View(4, 1, (_, r) => b = r));
        var grid = new Grid([8, Track.Fill(), 10], [1, Track.Fill()]) { RightToLeft = true, Gap = 1 }
            .Add(flex, 0, 0, 3).Add(new View(1, 1, (_, r) => c = r), 0, 1, 2);
        var app = StageTest.Create(f => f.Render(grid)).WithSize(30, 4);
        app.Render();
        Assert.Equal(6, a.Width);
        Assert.Equal(23, b.Width);
        Assert.Equal(new Rect(11, 2, 19, 2), c);
        app.WithSize(6, 1).Render();
        Assert.Equal(6, b.Right);
    }
}
