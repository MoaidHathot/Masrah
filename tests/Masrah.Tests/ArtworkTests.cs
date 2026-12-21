using System.Numerics;

namespace Masrah.Tests;

public sealed class ArtworkTests
{
    [Fact]
    public void ExistingPixelAndShaderCallsOptInTogetherAndExplicitGlyphModesStayPortable()
    {
        var app = Stage.Create().WithDisplay(new(CellSize: new(9, 21))).Draw(f =>
        {
            f.Pixels(new(0, 0, 10, 5), p => p.Clear(Vector3.One));
            f.ParallelShader(new(10, 0, 10, 5), _ => Rgb.Purple);
            f.Shader(new(20, 0, 10, 5), _ => Rgb.Cyan, PixelMode.Braille);
            f.Artwork(new(0, 5, 15, 5), p => p.SetPixel(0, 0, Rgb.White), level: Quality.Low);
            f.Artwork(new(15, 5, 15, 5), p => p.Clear(Vector3.One), level: Quality.Cells);
        });
        Canvas Render(bool native = true, bool snapshot = false) => app.RenderAt(30, 10, TimeSpan.Zero,
            nativeImages: native, snapshot: snapshot);
        Assert.Empty(Render().Images);
        app.WithAdaptiveQuality(o => { o.Level = Quality.Native; o.TargetFps = 30; o.Maximum = Quality.Medium; });
        Assert.Equal(30, app.Display.Fps);
        var c = Render();
        Assert.Equal(3, c.Images.Count);
        Assert.Equal((40, 40), (c.Images[0].Image.Width, c.Images[0].Image.Height));
        Assert.Equal((40, 40), (c.Images[1].Image.Width, c.Images[1].Image.Height));
        Assert.Equal((30, 20), (c.Images[2].Image.Width, c.Images[2].Image.Height));
        Assert.Empty(Render(false).Images);
        Assert.Empty(Render(snapshot: true).Images);
        app.EnableDiagnostics().Diagnostics.Inspecting = true;
        Assert.Empty(Render().Images);
    }

    [Fact]
    public void OverlaysCutOutWideLabelsWithoutMakingNewPacketsOnEveryFrame()
    {
        int x = 5;
        var stage = Stage.Create().WithAdaptiveQuality(o => o.Level = Quality.Native)
            .WithDisplay(new(CellSize: new(7, 13))).Draw(f =>
            {
                f.Artwork(f.Bounds, p => p.Shader(px => Rgb.Lerp(Rgb.Cyan, Rgb.Purple, px.UV.X)));
                f.Canvas.Text(x, 4, "海!", Rgb.White);
                f.Canvas.Register(new(x, 4, 3, 1), "label");
            });
        var writer = new AnsiWriter { ImagePixels = new(7, 13) };
        Canvas Render() => stage.RenderAt(31, 9, TimeSpan.Zero, nativeImages: true);
        var c = Render();
        Assert.Equal(31 * 9 - 3, c.Images.Sum(i => i.Columns * i.Rows));
        Assert.DoesNotContain(c.Images, i => !i.Bounds.Intersect(new Rect(5, 4, 3, 1)).IsEmpty);
        Assert.Equal("label", c.HitTest(6, 4, out _));
        Assert.Contains("海!", writer.Render(c));
        Assert.Empty(writer.Render(Render()));
        x = 10;
        var moved = Render();
        Assert.Contains(moved.Images, i => i.Contains(5, 4));
        Assert.DoesNotContain(moved.Images, i => i.Contains(11, 4));
        writer.RenderUtf8(moved);
        Assert.Equal(2, writer.Stats.ImagesSent);
        Assert.Empty(writer.Render(Render()));
    }

    [Fact]
    public void CaptionFragmentsShareOneSixelPaletteButUnchangedPixelsStayOnScreen()
    {
        var left = Rgb.Hex(0xff0000);
        var app = Stage.Create().WithDisplay(new(CellSize: new(6, 12))).WithAdaptiveQuality(o => o.Level = Quality.Native)
            .Draw(f =>
            {
                f.Artwork(f.Bounds, p => p.Shader(v => v.UV.X < .5f ? left : Rgb.Hex(0x0000ff)));
                for (int y = 0; y < f.Bounds.Height; y++) f.Canvas.Text(9, y, "||", Rgb.White);
            });
        var writer = new AnsiWriter { ImagePixels = new(6, 12) };
        string Paint() => writer.Render(app.RenderAt(20, 6, TimeSpan.Zero, nativeImages: true));
        var wire = Paint();
        Assert.Equal(2, writer.Stats.ImagesSent);
        Assert.Equal(2, wire.Split(";2;100;0;0").Length - 1);
        Assert.Equal(2, wire.Split(";2;0;0;100").Length - 1);
        left = Rgb.Cyan;
        Assert.NotEmpty(Paint());
        Assert.Equal(1, writer.Stats.ImagesSent);
        Assert.Empty(Paint());
    }

    [Fact]
    public void ACustomLoopLearnsOncePerPictureAndResumesAfterAHighResolutionStill()
    {
        var control = new ArtworkQuality(new() { Minimum = Quality.Low, TargetFps = 50 });
        var c = new Canvas(24, 6) { NativeImages = true };
        var label = new ArtworkLayer();
        var mascot = new ArtworkLayer();
        int tick = 0;
        void Draw(int writeMs, bool held = false)
        {
            var timing = new FrameTiming(1.Milliseconds(), 1.Milliseconds(), writeMs.Milliseconds(), default);
            control.BeginFrame(c.Bounds, new(9, 21), ImageProtocol.Kitty, (20 * tick++).Milliseconds(), timing, paused: held);
            c.Clear(default);
            mascot.Begin(c, new(0, 0, 8, 6), control);
            mascot.Surface.Clear(Vector3.One);
            mascot.Present();
            label.Begin(c, new(8, 0, 16, 6), control, level: Quality.Cells);
            label.Present();
            c.FinishArtwork();
            Assert.Single(c.Images);
        }
        for (int i = 0; i < 150; i++) Draw(1);
        Assert.Equal(Quality.Medium, mascot.Level);
        for (int i = 0; i < 20; i++) Draw(50);
        Assert.Equal(Quality.Low, mascot.Level);
        Draw(1, true);
        Assert.Equal(Quality.Native, mascot.Level);
        Draw(100);
        Assert.Equal(Quality.Low, mascot.Level);
        control.Step(1);
        for (int i = 0; i < 30; i++) Draw(80);
        Assert.Equal(Quality.Medium, mascot.Level);
        Assert.Equal(Quality.Cells, label.Level);
    }

    [Fact]
    public void TheFrameBudgetIncludesAllRegionsAndResetsOnTheNextFrame()
    {
        var app = Stage.Create().WithDisplay(new(CellSize: new(8, 16))).WithAdaptiveQuality(o =>
        {
            o.MaxPixels = 1600;
            o.Level = Quality.Medium;
        }).Draw(f =>
        {
            f.Artwork(new(0, 0, 10, 5), p => p.Clear(Vector3.One));
            f.Artwork(new(10, 0, 10, 5), p => p.Clear(Vector3.UnitX));
        });
        for (int i = 0; i < 3; i++)
        {
            var c = app.RenderAt(20, 5, i.Seconds(), nativeImages: true);
            Assert.Equal(new Rect(0, 0, 10, 5), Assert.Single(c.Images).Bounds);
            Assert.True(c[15, 1].Background is { R: > 250, G: 0, B: 0 });
        }
    }

    [Fact]
    public void DrawingCoordinatesAndMouseStayInTheSameCellAtOddSamplePitches()
    {
        var stage = Stage.Create().WithDisplay(new(CellSize: new(9, 21))).WithAdaptiveQuality(o => o.Level = Quality.Native)
            .Draw(f => f.Draw2D(new(2, 1, 15, 7), drawing =>
            {
                drawing.ViewBox(0, 0, 320, 180);
                var p = drawing.ToPixel(drawing.FromCell(12, 3));
                Assert.InRange(Math.Abs(p.X - 112.5f), 0, .001f);
                Assert.InRange(Math.Abs(p.Y - 73.5f), 0, .001f);
            }));
        Assert.Equal(135, Assert.Single(stage.RenderAt(20, 10, TimeSpan.Zero, nativeImages: true).Images).Image.Width);
    }
}
