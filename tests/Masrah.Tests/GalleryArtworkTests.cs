using Masrah.Playground;
using Masrah.Testing;

namespace Masrah.Tests;

public sealed class GalleryArtworkTests
{
    private static Stage Demo(string name) => new Gallery().Create(Options.Parse([name, "--detail", "medium", "--cell-size", "6x12"]));

    [Theory]
    [InlineData("soundings")]
    [InlineData("train")]
    [InlineData("particles")]
    [InlineData("plasma")]
    [InlineData("aquarium")]
    [InlineData("solar-system")]
    [InlineData("raytracing")]
    [InlineData("dashboard")]
    [InlineData("acre")]
    [InlineData("prism")]
    [InlineData("workshop")]
    [InlineData("studio")]
    [InlineData("flight")]
    [InlineData("observatory")]
    [InlineData("afterglow")]
    [InlineData("city")]
    [InlineData("lumina")]
    [InlineData("atelier")]
    [InlineData("skyport")]
    [InlineData("turntable")]
    public void AdaptiveScenesKeepTextExposedAndStopSendingOnHold(string name)
    {
        var stage = Demo(name);
        Canvas Render(params InputEvent[] inputs) => stage.RenderAt(144, 46, 2.Seconds(), inputs, nativeImages: true);
        var c = Render();
        Assert.NotEmpty(c.Images);
        foreach (var image in c.Images)
        {
            Assert.Equal((image.Columns * 3, image.Rows * 6), (image.Image.Width, image.Image.Height));
            for (int y = image.Y; y < image.Bounds.Bottom; y++)
                Assert.DoesNotContain(c.Row(y).Slice(image.X, image.Columns).ToArray(), cell => cell.Glyph != ' ');
        }
        var writer = new AnsiWriter { ImagePixels = new(6, 12) };
        stage.Paused = true;
        writer.RenderUtf8(Render());
        Assert.Empty(writer.Render(Render()));
        Render(new KeyInput(ConsoleKey.F9), new KeyInput(ConsoleKey.Subtract));
        Assert.Equal(Quality.Low, stage.Quality.Mode);
        Assert.Contains("F9 DETAIL", c.ToPlainText());
        Render(new KeyInput(ConsoleKey.Subtract), new KeyInput(ConsoleKey.Escape));
        Assert.False(stage.QuitRequested);
        Assert.Empty(c.Images);
        stage.EndSession();
    }

    [Fact]
    public void TrainSpeedAndViewerZoomRemainAvailableAndTheDetailBarNeverChangesThem()
    {
        var train = StageTest.Create(Demo("train")).WithSize(120, 40);
        train.Type("+");
        Assert.Equal(1.25, train.Stage.Speed);
        train.Key(ConsoleKey.F9);
        train.Type("-");
        Assert.Equal(1.25, train.Stage.Speed);
        Assert.Equal(Quality.Low, train.Stage.Quality.Mode);
        var map = StageTest.Create(Demo("observatory")).WithSize(120, 40);
        map.Type("+");
        var stars = Assert.IsType<Observatory>(map.Stage.CurrentScene);
        Assert.True(stars.Zoom > 1);
        Assert.Equal(Quality.Medium, map.Stage.Quality.Mode);
    }

    [Fact]
    public void SharedPreferenceSurvivesBrowsingAndGalleryOverlays()
    {
        var ui = StageTest.Create(Demo("plasma")).WithSize(120, 40);
        ui.NativeImages = true;
        ui.Writer.ImagePixels = new(6, 12);
        ui.Render();
        ui.Type("-");
        Assert.Equal(Quality.Low, ui.Stage.Quality.Mode);
        foreach (var key in new[] { ConsoleKey.F1, ConsoleKey.F2 })
        {
            ui.Key(key);
            if (key == ConsoleKey.F1) Assert.Empty(ui.Canvas.Images);
            else
            {
                Assert.NotEmpty(ui.Canvas.Images);
                Assert.Equal(Quality.Low, ui.Stage.Quality.Level);
                Assert.All(ui.Canvas.Images, tile => Assert.True(tile.Bounds.Right <= 48));
            }
            ui.Key(ConsoleKey.Escape);
            Assert.NotEmpty(ui.Canvas.Images);
        }
        ui.Type("]");
        ui.Advance(1.Seconds());
        ui.ExpectScene<Aquarium>();
        Assert.Equal(Quality.Low, ui.Stage.Quality.Level);
        Assert.NotEmpty(ui.Canvas.Images);
    }

    [Fact]
    public void AcreSourceCropsTheOriginalCameraAndScrollingReusesTheExposedView()
    {
        var stage = new Gallery().Create(Options.Parse(["acre", "--view", "port", "--no-motion", "--detail", "high", "--cell-size", "9x21"]));
        var ui = StageTest.Create(stage).WithSize(269, 70);
        ui.NativeImages = true;
        ui.Writer.ImagePixels = new(9, 21);
        var original = ui.Canvas.Images.Single(i => i.Contains(30, 10));
        ui.Key(ConsoleKey.F2);
        ui.ExpectVisible("Acre.cs");
        ui.ExpectVisible("MANUAL HIGH");
        Assert.Empty(ui.Canvas.Hotspots);
        var exposed = Assert.Single(ui.Canvas.Images);
        Assert.Equal(new Rect(0, 0, 169, 68), exposed.Bounds);
        Assert.Equal((169 * 6, 68 * 14), (exposed.Image.Width, exposed.Image.Height));
        for (int row = original.Y * 14; row < exposed.Image.Height; row++)
        {
            int offset = (row - original.Y * 14) * original.Image.Width * 3;
            int stride = exposed.Image.Width * 3;
            Assert.True(original.Image.Pixels.Slice(offset, stride).SequenceEqual(exposed.Image.Pixels.Slice(row * stride, stride)));
        }
        ui.Key(ConsoleKey.PageDown);
        Assert.Equal(0, ui.Stats.ImagesSent);
        ui.Key(ConsoleKey.F1);
        Assert.Empty(ui.Canvas.Images);
        ui.Key(ConsoleKey.Escape);
        Assert.Equal(exposed.Bounds, Assert.Single(ui.Canvas.Images).Bounds);
        ui.WithSize(80, 26).Render();
        Assert.Empty(ui.Canvas.Images);
        ui.WithSize(120, 40).Render();
        Assert.Equal(48, Assert.Single(ui.Canvas.Images).Columns);
        ui.Key(ConsoleKey.F2);
        Assert.Equal(Quality.High, stage.Quality.Level);
        Assert.Contains(ui.Canvas.Images, tile => tile.Contains(119, 20));
        Assert.Contains(ui.Canvas.Hotspots, hit => hit.Id == "acre-picture");
    }
}
