using Masrah.Playground;
using Masrah.Testing;

namespace Masrah.Tests;

public sealed class SoundingsDetailTests
{
    private static Stage Scene(params string[] args) => new Gallery().Create(Options.Parse(["soundings", .. args]));

    [Fact]
    public void LiveStepsLockTheDisplayedLevelAndAutoRestoresTheSharpHold()
    {
        var ui = StageTest.Create(Scene("--view", "flight", "--cell-size", "9x21")).WithSize(120, 40);
        ui.NativeImages = true;
        ui.Writer.ImagePixels = new(9, 21);
        ui.Key(ConsoleKey.Spacebar);
        ui.ExpectVisible("AUTO NATIVE HD");
        int full = ui.Stats.BytesWritten;
        foreach (var (name, width, height) in new[] { ("HIGH", 720, 532), ("MEDIUM", 480, 304), ("LOW", 240, 152) })
        {
            ui.Key(ConsoleKey.None, '-');
            ui.ExpectVisible($"MANUAL {name}");
            var image = Assert.Single(ui.Canvas.Images);
            Assert.Equal(new Rect(0, 0, 120, 38), image.Bounds);
            Assert.Equal((width, height), (image.Image.Width, image.Image.Height));
            Assert.Contains("q\"1;1;1080;798", ui.Output); // physical size stays constant
            if (name == "LOW") Assert.True(ui.Stats.BytesWritten < full);
            ui.Advance(1.Seconds());
            Assert.Same(image.Image, Assert.Single(ui.Canvas.Images).Image);
            Assert.Empty(ui.Output);
        }
        ui.Key(ConsoleKey.Subtract);
        ui.Key(ConsoleKey.Subtract);
        ui.ExpectVisible("MANUAL CELLS");
        Assert.Empty(ui.Canvas.Images);
        ui.Key(ConsoleKey.Add);
        ui.Key(ConsoleKey.None, '=');
        ui.Key(ConsoleKey.None, '+');
        ui.ExpectVisible("MANUAL HIGH");
        ui.Key(ConsoleKey.A, 'a');
        ui.ExpectVisible("AUTO NATIVE HD");
        Assert.Equal(1080, Assert.Single(ui.Canvas.Images).Image.Width);
        ui.Key(ConsoleKey.C, 'c');
        ui.Type("lower detail");
        ui.Enter();
        ui.ExpectVisible("MANUAL HIGH");
        ui.Key(ConsoleKey.C, 'c');
        ui.Type("automatic detail");
        ui.Enter();
        ui.ExpectVisible("AUTO NATIVE HD");
    }

    [Theory]
    [InlineData("low")]
    [InlineData("medium")]
    [InlineData("high")]
    public void ReducedDetailPreservesCameraTimeAndTheDisplayedPlaneHit(string detail)
    {
        var ui = StageTest.Create(Scene("--detail", detail, "--view", "flight", "--cell-size", "9x21")).WithSize(159, 47);
        ui.NativeImages = true;
        ui.Writer.ImagePixels = new(9, 21);
        ui.Render();
        ui.Advance(2.Seconds());
        ui.ExpectVisible("MANUAL " + detail.ToUpperInvariant());
        var direct = Assert.Single(ui.Canvas.Images).Image;
        ui.Key(ConsoleKey.None, '-');
        ui.Key(ConsoleKey.None, '+');
        Assert.True(direct.Pixels.SequenceEqual(Assert.Single(ui.Canvas.Images).Image.Pixels));
        ui.ClickAt(119, 7);
        ui.ExpectVisible("Floatplane");
    }

    [Fact]
    public void HoldResolvesTheBayInPhysicalPixelsAndLeavesTheDockInteractive()
    {
        var ui = StageTest.Create(Scene("--view", "flight", "--cell-size", "9x21")).WithSize(119, 40);
        ui.Writer.ImagePixels = new(9, 21);
        ui.NativeImages = true;
        Assert.Empty(ui.Canvas.Images);
        ui.Key(ConsoleKey.Spacebar);
        var hd = Assert.Single(ui.Canvas.Images);
        Assert.Equal(new Rect(0, 0, 119, 38), hd.Bounds);
        Assert.Equal((1071, 798), (hd.Image.Width, hd.Image.Height));
        Assert.Contains("\x1bP0;1;0q\"1;1;1071;798", ui.Output, StringComparison.Ordinal);
        Assert.Contains("F1 gallery", ui.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(ui.Canvas.Hotspots, h => h.Id == "camera" && !h.Area.Intersect(hd.Bounds).IsEmpty);
        ui.Advance(1.Seconds());
        Assert.Same(hd.Image, Assert.Single(ui.Canvas.Images).Image);
        Assert.Empty(ui.Output);
        ui.Key(ConsoleKey.N, 'n');
        var night = Assert.Single(ui.Canvas.Images);
        Assert.NotEqual(hd.Image.GetPixel(0, 0), night.Image.GetPixel(0, 0));
        ui.Key(ConsoleKey.R, 'r');
        Assert.NotSame(night.Image, Assert.Single(ui.Canvas.Images).Image);
        ui.Key(ConsoleKey.D3, '3');
        Assert.Equal(1, ui.Stats.ImagesSent);
        ui.Key(ConsoleKey.Spacebar);
        Assert.Empty(ui.Canvas.Images);
        Assert.True(ui.Stats.ChangedCells >= 119 * 38);
    }

    [Fact]
    public void LiveDetailKeepsHitsOnTheDisplayedPoseAndRetiresBeforePopups()
    {
        var ui = StageTest.Create(Scene("--view", "flight", "--cell-size", "5x11")).WithSize(160, 47);
        ui.NativeImages = true;
        ui.Writer.ImagePixels = new(5, 11);
        ui.Render();
        ui.Key(ConsoleKey.H, 'h');
        var first = Assert.Single(ui.Canvas.Images).Image;
        ui.Advance(2.Seconds());
        Assert.NotSame(first, Assert.Single(ui.Canvas.Images).Image);
        ui.ClickAt(120, 7);
        ui.ExpectVisible("Floatplane");
        var guide = Assert.Single(ui.Canvas.Images);
        Assert.True(guide.Columns < 38);
        ui.Advance(100.Milliseconds());
        Assert.Same(guide.Image, Assert.Single(ui.Canvas.Images).Image);
        Assert.Equal(0, ui.Stats.ImagesSent);
        ui.Key(ConsoleKey.Escape);
        ui.Key(ConsoleKey.F2);
        var besideCode = Assert.Single(ui.Canvas.Images);
        Assert.Equal(new Rect(0, 0, 64, 45), besideCode.Bounds);
        Assert.Equal((320, 495), (besideCode.Image.Width, besideCode.Image.Height));
        ui.ExpectVisible("Soundings.cs");
        ui.Key(ConsoleKey.Escape);
        foreach (var key in new[] { ConsoleKey.F1, ConsoleKey.C })
        {
            Assert.Equal(160, Assert.Single(ui.Canvas.Images).Columns);
            ui.Key(key);
            Assert.Empty(ui.Canvas.Images);
            ui.Key(ConsoleKey.Escape);
        }
        ui.Key(ConsoleKey.X, 'x');
        Assert.Empty(ui.Canvas.Images);
        ui.ExpectVisible("SPOTLIGHT");
    }

    [Fact]
    public void WideAndTallViewsSplitOnlyOnCellBoundariesAndReuseUnchangedTiles()
    {
        var stage = Scene("--detail", "native", "--cell-size", "9x21", "--no-motion");
        foreach (var (w, h) in new[] { (269, 22), (55, 112) })
        {
            var c = stage.RenderAt(w, h, TimeSpan.Zero, nativeImages: true);
            Assert.Equal(2, c.Images.Count);
            Assert.True(c.Images[0].Bounds.Intersect(c.Images[1].Bounds).IsEmpty);
            Assert.Equal(w * (h - 2), c.Images.Sum(i => i.Columns * i.Rows));
            foreach (var tile in c.Images)
            {
                Assert.Equal((tile.Columns * 9, tile.Rows * 21), (tile.Image.Width, tile.Image.Height));
                Assert.InRange(Math.Max(tile.Image.Width, tile.Image.Height), 1, ImageGeometry.SixelLimit);
                Assert.True(tile.Bounds.Bottom <= h - 2);
            }
            var writer = new AnsiWriter { ImagePixels = new(9, 21) };
            writer.Render(c);
            Assert.Equal(2, writer.Stats.ImagesSent);
            Assert.Empty(writer.Render(stage.RenderAt(w, h, TimeSpan.Zero, nativeImages: true)));
        }
        Assert.Empty(stage.RenderAt(400, 160, TimeSpan.Zero, nativeImages: true).Images);
        Assert.Empty(stage.RenderAt(30, 10, TimeSpan.Zero, nativeImages: true).Images);
    }

    [Theory]
    [InlineData("--detail", "cells")]
    [InlineData("--detail", "native", "--ascii")]
    [InlineData("--detail", "native", "--image", "blocks")]
    [InlineData("--detail", "native", "--color", "none")]
    public void PortableModesNeverSendBackdropPackets(params string[] options)
    {
        var stage = Scene(["--no-motion", "--cell-size", "9x21", .. options]);
        var c = stage.RenderAt(112, 32, TimeSpan.Zero, nativeImages: true);
        Assert.Empty(c.Images);
        Assert.Contains("PUGET SOUND", c.ToPlainText());
        Assert.Contains(c.Cells.Take(112 * 30), cell => cell.Glyph != ' ');
    }

    [Fact]
    public void LateNegotiationAndFontChangesRebuildAtTheNewDensity()
    {
        var stage = Scene("--detail", "native", "--cell-size", "7x13");
        Canvas Render(bool native, bool snapshot = false) => stage.RenderAt(101, 37, TimeSpan.Zero, nativeImages: native, snapshot: snapshot);
        Assert.Empty(Render(false).Images);
        Assert.Equal(707, Assert.Single(Render(true).Images).Image.Width);
        stage.WithDisplay(stage.Display with { CellSize = new(9, 21) });
        Assert.Equal(909, Assert.Single(Render(true).Images).Image.Width);
        Assert.Empty(Render(true, true).Images);
        Assert.Empty(Render(false).Images);
        Assert.Throws<ArgumentException>(() => Options.Parse(["--detail", "unknown"]));
        Assert.Equal(Quality.Native, Options.Parse(["train", "--detail", "native"]).Detail);
        Assert.Throws<ArgumentException>(() => Options.Parse(["--cell-size", "0x24"]));
    }

    [Fact]
    public void OversizeFontsCanStillUseASmallerGridAndRebuildAfterResize()
    {
        // The screen exceeds the four-megapixel source budget. Low still fits,
        // with transport limits applied to the destination, not the source.
        var stage = Scene("--detail", "low", "--cell-size", "24x48");
        var c = stage.RenderAt(120, 40, TimeSpan.Zero, nativeImages: true);
        Assert.Equal(2, c.Images.Count);
        Assert.Equal(120 * 38 * 8, c.Images.Sum(i => i.Image.Width * i.Image.Height));
        Assert.All(c.Images, tile => Assert.True(tile.Columns * 24 <= ImageGeometry.SixelLimit));
        var smaller = stage.RenderAt(72, 26, 1.Seconds(), nativeImages: true);
        Assert.Equal(new Rect(0, 0, 72, 24), Assert.Single(smaller.Images).Bounds);
        Assert.Empty(stage.RenderAt(400, 160, 2.Seconds(), nativeImages: true).Images);
        // Stepping up beyond the safe limit should stay at the sharpest
        // available level rather than request an oversized surface and fall back.
        stage.WithDisplay(stage.Display with { CellSize = new(48, 48) });
        stage.RenderAt(120, 40, 3.Seconds(), nativeImages: true);
        var up = new KeyInput(ConsoleKey.Add);
        var limited = stage.RenderAt(120, 40, 4.Seconds(), [up, up, up], nativeImages: true);
        Assert.Contains("MANUAL MEDIUM", limited.ToPlainText());
        Assert.Equal(120 * 38 * 32, limited.Images.Sum(i => i.Image.Width * i.Image.Height));
    }

    [Fact]
    public void ChangingDensityCannotIntroduceABreachingOrcaAtTheWaterline()
    {
        // A 624px sheet rounds the 22-unit skyline shift slightly down. That
        // used to add an extra whale just above the surface at this resolution.
        var stage = Scene("--view", "waterline", "--detail", "native", "--cell-size", "6x12");
        var ui = StageTest.Create(stage).WithSize(180, 54);
        ui.NativeImages = true;
        ui.Writer.ImagePixels = new(6, 12);
        ui.ClickAt(110, 25); // open water
        Assert.DoesNotContain("FIELD GUIDE", ui.Text);
        ui.ClickAt(68, 38); // submerged adult
        ui.ExpectVisible("Orca");
    }

    [Fact]
    public void NativeTourUsesTheSameCameraAndShaderForDirectAndOrderedDraws()
    {
        var fast = Scene("--detail", "native", "--cell-size", "7x15", "--night", "--rain");
        var serial = Scene("--detail", "native", "--cell-size", "7x15", "--night", "--rain", "--serial");
        RgbImage Image(Stage stage, double seconds) => Assert.Single(stage.RenderAt(100, 38,
            TimeSpan.FromSeconds(seconds), nativeImages: true).Images).Image;
        foreach (double time in new[] { 0, 6.67, 10.5, 14, 19 })
            Assert.True(Image(fast, time).Pixels.SequenceEqual(Image(serial, time).Pixels));
        var direct = Scene("--detail", "native", "--cell-size", "7x15", "--night", "--rain");
        Assert.True(Image(fast, 19).Pixels.SequenceEqual(Image(direct, 19).Pixels));
    }
}
