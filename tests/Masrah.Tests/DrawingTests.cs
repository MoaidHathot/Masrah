using Masrah.Testing;
using System.Numerics;

namespace Masrah.Tests;

public class DrawingTests
{
    [Fact]
    public void PartialPixelOverwriteDetachesBothWideEdgesAndOccludesNativeImages()
    {
        var canvas = new Canvas(20, 6) { NativeImages = true };
        canvas.Text(0, 0, "大字大字", Rgb.White);
        canvas.Image(new(2, 2, 3, 2), new RgbImage(1, 1, [1, 2, 3]));
        Assert.Single(canvas.Images);
        canvas.PushClip(new(1, 0, 6, 5));
        new PixelSurface(20, 6).Present(canvas, 0, 0, Rgb.Black);
        canvas.PopClip();
        Assert.Empty(canvas.Images);
        Assert.All(canvas.Cells, c => Assert.False(c.IsContinuation));
        Assert.Equal(' ', canvas[0, 0].Glyph);
    }
    [Fact]
    public void DirtyArtworkRepaintsOnlyRequestedCellsAndResetsOnResize()
    {
        var calls = new List<Rect>();
        var layer = new CachedArtwork(50, 20, (surface, damage) =>
        {
            calls.Add(damage);
            for (var y = damage.Y * 4; y < damage.Bottom * 4; y++)
                surface.Row(y).Slice(damage.X * 2, damage.Width * 2).Fill(calls.Count == 1 ? Vector3.UnitX : Vector3.UnitY);
        });
        var app = StageTest.Create(f => f.Render(layer)).WithSize(50, 20);
        app.ExpectIdle();
        Assert.Single(calls);
        layer.Invalidate(new(2, 2, 1, 1));
        layer.Invalidate(new(3, 2, 2, 1));
        app.Render();
        Assert.Equal(new Rect(2, 2, 3, 1), calls[^1]);
        Assert.Equal(3, app.Stats.ChangedCells);
        app.WithSize(60, 10).Render();
        Assert.Equal(new Rect(0, 0, 60, 10), calls[^1]);
    }

    [Fact]
    public void LayoutRetargetingReversesWithoutTeleporting()
    {
        var item = Text.Create("Hello").AnimateLayout(1.Seconds());
        var test = StageTest.Create(f => f.Render(item));
        test.Render();
        test.Advance(500.Milliseconds());
        Assert.Equal(50, item.Bounds.Width);
        item.Visible = false;
        test.Render();
        Assert.Equal(50, item.Bounds.Width);
        test.Advance(1.Seconds());
        Assert.True(item.Bounds.IsEmpty);
        test.ExpectIdle();
    }
    [Fact]
    public void PhysicalAspectInverseClipAndZoomShareTheSameCoordinates()
    {
        var surface = new PixelSurface(50, 25);
        var draw = new Drawing2D(surface, new(8, 24));
        var camera = new Camera2D { Position = new(10, 10) };
        draw.ViewBox(0, 0, 20, 20, camera: camera);
        var point = new Vector2(12, 11);
        var pixel = draw.ToPixel(point);
        Assert.True(Vector2.Distance(draw.ToWorld(pixel), point) < .001);
        camera.ZoomAt(point, 2);
        draw.ViewBox(0, 0, 20, 20, camera: camera);
        Assert.True(Vector2.Distance(draw.ToPixel(point), pixel) < .001);
        var matrix = draw.Transform;
        using (draw.Save())
        {
            draw.Translate(12, 11);
            draw.Clip([new(0, -2), new(5, -2), new(5, 2), new(0, 2)]);
            draw.Rotate(.1f);
            draw.Scale(-1, 1);
            draw.FillCircle(0, 0, 2, Rgb.White);
            Assert.True(draw.HitCircle(pixel + Vector2.UnitX, default, 2));
            Assert.False(draw.HitCircle(pixel - Vector2.UnitX, default, 2));
        }
        Assert.Equal(matrix, draw.Transform);
        Assert.Equal(Vector3.Zero, surface.Row((int)pixel.Y)[(int)pixel.X - 1]);
        Assert.Equal(Vector3.One, surface.Row((int)pixel.Y)[(int)pixel.X + 1]);
    }

    [Fact]
    public void BoundedSimulationAndQuietControlsAreIndependent()
    {
        var count = 0;
        var stage = Stage.Create().WithFixedUpdate(120, 8).WithMotion(MotionPolicy.None).Update(_ => count++)
            .Draw(f => f.Button("go", f.Bounds.Row(0, 3), "Begin"));
        var test = StageTest.Create(stage);
        test.Render();
        test.Advance(25.Milliseconds());
        Assert.Equal(3, count);
        test.Advance(1.Seconds());
        Assert.Equal(11, count);
        Assert.Equal(112, stage.Simulation!.Dropped);
        Assert.Equal(0, test.Stats.BytesWritten);
        stage.Paused = true;
        test.Advance(1.Seconds());
        Assert.Equal(11, count);
    }
}
