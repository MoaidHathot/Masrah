namespace Masrah.Tests;

public class CameraTests
{
    [Fact]
    public void FractionalEdgesAreContinuousAndObsoleteReportsCannotStretchPictures()
    {
        var reports = new TerminalReports();
        reports.Accept("4;760;1125t"); reports.Accept("6;19;9t");
        var g = reports.Geometry(120, 40, new());
        Assert.Equal(9.375, g.Width);
        Assert.Equal(1125, Enumerable.Range(0, 120).Sum(i => g.PixelBounds(new(i, 0, 1, 1)).Width));
        Assert.Equal(9, reports.Geometry(60, 40, new()).Width);
        Assert.Equal(10, reports.Geometry(120, 40, new(CellSize: new(10, 18))).Width);
        reports.ExpectSizeReply();
        Assert.Null(reports.WindowPixels);
        Assert.Equal(9, reports.Geometry(120, 40, new()).Width);
    }

    [Fact]
    public void WheelAndPanShareTheSamePointerMappingAndStopAtEdges()
    {
        var navigation = new ViewportController();
        navigation.Configure(new(8, 4, 100, 50), new(9, 18), 1024, 1024);
        var before = navigation.View.ToSource(30.5, 27.5);
        var wheel = new MouseInput(MouseKind.WheelUp, 0, 30, 27) { Steps = .25 };
        for (int i = 0; i < 32; i++) navigation.Handle(wheel);
        Assert.Equal(2, navigation.Zoom, 10);
        var (x, y) = navigation.View.ToScreen(before.U, before.V);
        Assert.Equal(30.5, x, 9); Assert.Equal(27.5, y, 9);
        navigation.Pan(1000, 1000);
        Assert.Equal(108, navigation.View.Left + navigation.View.Width, 9);
        navigation.ZoomTo(1, true); navigation.Advance(.1, reducedMotion: true);
        Assert.False(navigation.Moving);
    }

    [Fact]
    public void ZoomedVisibleTextureRefinesAndKeepsPlacementIdentities()
    {
        var inspector = new ImageInspector();
        var canvas = new Canvas(270, 70) { NativeImages = true };
        var image = new RgbImage(60, 40, new byte[60 * 40 * 3]);
        void Render(double time)
        {
            canvas.Clear(default);
            inspector.Draw(canvas, canvas.Bounds, image, ImageProtocol.Sixel, new(9.375, 19), Rgb.Black, time);
        }
        Render(0);
        inspector.Handle(new MouseInput(MouseKind.WheelUp, 0, 130, 35) { Steps = 24 });
        Render(.1);
        Assert.InRange(inspector.SampleCount, 1, inspector.Quality.PreviewPixels);
        Render(.3);
        Assert.Equal(2531 * 1330, inspector.SampleCount);
        var tiles = canvas.Images.ToArray();
        Assert.Equal(2, tiles.Length);
        Assert.Equal(2531, tiles.Sum(t => t.SixelSize!.Value.Width));
        Render(.4);
        Assert.Equal(tiles, canvas.Images);
    }

    [Fact]
    public void AnnotationKeepsTheSurroundingImageNativeAndFollowsTheCamera()
    {
        var inspector = new ImageInspector();
        string? hit = null;
        inspector.AnnotationClicked += label => hit = label;
        inspector.Annotate(.5, .5, "star", "pick");
        var canvas = new Canvas(60, 30) { NativeImages = true };
        var picture = new RgbImage(100, 100, new byte[30000]);
        var writer = new AnsiWriter { ImagePixels = new(2, 4) };
        void Render()
        {
            canvas.Clear(default);
            inspector.Draw(canvas, canvas.Bounds, picture, ImageProtocol.Sixel, new(2, 4), default, 0);
            writer.Render(canvas);
        }
        Render(); Assert.Equal(4, canvas.Images.Count);
        Assert.DoesNotContain(canvas.Images, p => p.Contains(31, 15));
        Assert.Equal('p', canvas[30, 15].Glyph);
        Render(); Assert.Equal(0, writer.Stats.ImagesSent);
        inspector.Camera.ZoomTo(2); inspector.Camera.Pan(7, 2); Render();
        inspector.Handle(new MouseInput(MouseKind.Press, 0, 23, 13)); Assert.Equal("star", hit);
    }

    [Fact]
    public void DrawingViewportAndWorldPickingAgreeAfterPan()
    {
        var camera = new ViewportController();
        var stage = Stage.Create().Draw(f => f.Viewport(f.Bounds, camera, 100, 80, drawing =>
        {
            var (u, v) = camera.View.ToSource(24.5, 18.5);
            var point = drawing.FromCell(24, 18);
            Assert.Equal(u * 100, point.X, 4); Assert.Equal(v * 80, point.Y, 4);
        }));
        stage.RenderAt(60, 30, TimeSpan.Zero);
        camera.ZoomTo(2); camera.Pan(-3, 7);
        stage.RenderAt(60, 30, TimeSpan.FromMilliseconds(16));
    }

    [Fact]
    public void LargeBracketedPasteDoesNotTurnItsTailIntoKeyboardShortcuts()
    {
        var input = new TerminalInput(new());
        var text = new string('x', 999_999) + "🙂abcdeq\e[A";
        foreach (char c in "\e[200~" + text + "\e[201~") input.Feed(new(c, 0, false, false, false), 1);
        var pasted = new System.Text.StringBuilder();
        while (input.TryRead(out var e)) pasted.Append(Assert.IsType<PasteInput>(e).Text);
        Assert.Equal(text, pasted.ToString());
    }

    [Fact]
    public void WheelBurstsNeverConsumeHorizontalOrSubsequentKeys()
    {
        var input = new TerminalInput(new()) { CoalescePointer = true };
        foreach (char c in "\e[<80;5;2M\e[<80;5;2M\e[<82;5;2M\e[<81;5;2M\e[<81;5;2mq") input.Feed(new(c, 0, false, false, false), 3);
        Assert.True(input.TryRead(out var up)); Assert.Equal(2, ((MouseInput)up).WheelDelta);
        Assert.True(input.TryRead(out var left)); Assert.Equal(-1, ((MouseInput)left).HorizontalWheelDelta);
        Assert.True(input.TryRead(out var down)); Assert.Equal(-1, ((MouseInput)down).WheelDelta);
        Assert.True(input.TryRead(out var key)); Assert.Equal('q', ((KeyInput)key).Char);
        Assert.Equal(1, input.Coalesced);
    }
}
