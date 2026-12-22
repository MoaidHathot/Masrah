namespace Masrah.Tests;

public class DocumentTransportTests
{
    [Fact]
    public void TransparentRedDoesNotBleedIntoBlueAndTheMatteIsNotBakedIntoKitty()
    {
        var original = RgbImage.FromRgba(2, 1, [255, 0, 0, 0, 0, 0, 255, 255], Rgb.White);
        var scaled = original.Resize(3, 1, ImageFit.Stretch, Rgb.Black);
        Assert.Equal(new Rgb(0, 0, 128), scaled.GetPixel(1, 0));
        var c = new Canvas(3, 1) { NativeImages = true };
        c.Image(c.Bounds, scaled, ImageFit.Stretch);
        var writer = new AnsiWriter { Protocol = ImageProtocol.Kitty, ImagePixels = new(1, 1) };
        var packet = writer.Render(c);
        Assert.Contains("f=32", packet);
        Assert.Contains(Convert.ToBase64String(new byte[] { 0,0,0,0, 0,0,255,128, 0,0,255,255 }), packet);
    }

    [Fact]
    public void SixelRespectsMeasuredPixelEdgesOnFractionalCellGrids()
    {
        var c = new Canvas(32, 2) { NativeImages = true };
        var tile = new RgbImage(16, 2, new byte[96]);
        var writer = new AnsiWriter { Protocol = ImageProtocol.Sixel, ImagePixels = new(9, 19) };
        c.Images.Add(new ImagePlacement(0, 0, 16, 2, tile, ImageFit.FastStretch) { SixelSize = (150, 38) });
        c.Images.Add(new ImagePlacement(16, 0, 16, 2, tile, ImageFit.FastStretch) { SixelSize = (150, 38) });
        var frame = writer.Render(c);
        Assert.Equal(2, frame.Split("\"1;1;150;38").Length - 1);
        Assert.Empty(writer.Render(c));
        c.Images[1] = c.Images[1] with { SixelSize = null };
        Assert.Contains("\"1;1;144;38", writer.Render(c));
        Assert.Equal(1, writer.Stats.ImagesSent);
    }

    [Fact]
    public void StruckAndReversedSpansResetOnIdenticallyColouredText()
    {
        var c = new Canvas(2, 1);
        c.Set(0, 0, 'a', Rgb.White, Rgb.Cyan, CellStyle.Strikethrough | CellStyle.Reverse | CellStyle.DefaultBackground);
        c.Set(1, 0, 'b', Rgb.White, Rgb.Cyan);
        var data = new AnsiWriter().Render(c);
        Assert.Contains("\x1b[9m", data);
        Assert.Contains("\x1b[7m", data);
        Assert.Contains("\x1b[49ma\x1b[29m\x1b[27m\x1b[48;", data);
        Assert.Contains("\x1b[9m", new AnsiText(ColorMode.TrueColor).Style("old", style: CellStyle.Strikethrough));
    }

    [Theory]
    [InlineData(ImageProtocol.Sixel)]
    [InlineData(ImageProtocol.Kitty)]
    [InlineData(ImageProtocol.ITerm2)]
    public void ScrollKeepsPixelScaleAndReusesKittyUpload(ImageProtocol protocol)
    {
        var rgb = new byte[8 * 12 * 3];
        for (int i = 0; i < rgb.Length; i++) rgb[i] = (byte)i;
        var source = new RgbImage(8, 12, rgb);
        var c = new Canvas(10, 6) { NativeImages = true };
        var writer = new AnsiWriter { Protocol = protocol, ImagePixels = new(2, 3) };
        c.ImageWindow(new(0, 0, 4, 4), source, writer.ImagePixels);
        writer.Render(c);
        c.Clear(default);
        c.Clipped(new Rect(1, 0, 8, 5), view => view.ImageWindow(new(0, -1, 4, 4), source, writer.ImagePixels));
        var placement = Assert.Single(c.Images);
        Assert.Equal(new Rect(1, 0, 3, 3), placement.Bounds);
        Assert.Equal(source.GetPixel(2, 3), placement.Image.GetPixel(0, 0));
        Assert.Equal(source.GetPixel(7, 11), placement.Image.GetPixel(5, 8));
        var diff = writer.Render(c);
        if (protocol == ImageProtocol.Kitty)
        {
            Assert.Contains("a=p,", diff);
            Assert.Contains(",x=2,y=3,w=6,h=9", diff);
            Assert.DoesNotContain("a=T", diff);
            Assert.Equal(0, writer.Stats.ImagesSent);
        }
        else Assert.Equal(1, writer.Stats.ImagesSent);
        c.Clear(default);
        c.Clipped(new Rect(1, 0, 8, 5), view => view.ImageWindow(new(0, -1, 4, 4), source, writer.ImagePixels));
        Assert.Empty(writer.Render(c));
        c.Clear(default);
        if (protocol == ImageProtocol.Kitty) Assert.Contains("a=d,d=I,q=2,i=1", writer.Render(c));
        c.Ascii = true;
        c.ImageWindow(new(0, -1, 4, 4), source, writer.ImagePixels);
        Assert.Empty(c.Images);
    }

    [Fact]
    public void TransparentPixelsSurviveKittyAndPngWhileBlockSamplingUsesMatte()
    {
        var image = RgbImage.FromRgba(2, 1, [1, 2, 3, 0, 4, 5, 6, 255], Rgb.White);
        Assert.Equal(Rgb.White, image.GetPixel(0, 0));
        var c = new Canvas(2, 1) { NativeImages = true };
        c.ImageWindow(c.Bounds, image, new(1, 1), terminalBackground: true);
        Assert.True(c[0, 0].Style.HasFlag(CellStyle.DefaultBackground));
        var writer = new AnsiWriter { Protocol = ImageProtocol.Kitty, ImagePixels = new(1, 1), TmuxPassthrough = true };
        var output = writer.Render(c);
        Assert.Contains("\x1bPtmux;\x1b\x1b", output);
        Assert.Contains("f=32", output);
        Assert.Contains("AQIDAAQFBv8=", output);
        using var png = new MemoryStream();
        Png.Write(png, image.Crop(new Rect(0, 0, 1, 1)));
        Assert.Equal(6, png.ToArray()[25]);
    }

    [Fact]
    public void RepeatedImageAtBothPageEdgesRetainsIndependentKittyIds()
    {
        var image = new RgbImage(4, 8, new byte[96]);
        var canvas = new Canvas(10, 7) { NativeImages = true };
        var writer = new AnsiWriter { Protocol = ImageProtocol.Kitty, ImagePixels = new(1, 1) };
        string Draw(int y)
        {
            canvas.Clear(default);
            canvas.ImageWindow(new(0, y, 4, 8), image, writer.ImagePixels);
            canvas.ImageWindow(new(6, 5, 4, 8), image, writer.ImagePixels);
            return writer.Render(canvas);
        }
        Draw(-4);
        Assert.Equal(2, writer.Stats.ImagesSent);
        Assert.Empty(Draw(-4));
        var moved = Draw(-5);
        Assert.Contains("a=p,q=2,C=1,i=1", moved);
        Assert.DoesNotContain("i=2,", moved);
        Assert.Empty(Draw(-5));
        canvas.Clear(default);
        var retire = writer.Render(canvas);
        Assert.Contains("d=I,q=2,i=1", retire);
        Assert.Contains("d=I,q=2,i=2", retire);
    }

    [Fact]
    public void ScaledHeadingsAreProbedProtectedAndRetiredAtomically()
    {
        var probe = new TextSizingProbe();
        Assert.False(probe.Accept("?1;2c"));
        foreach (var cpr in new[] { "1;1R", "1;3R", "1;5R" }) Assert.True(probe.Accept(cpr));
        Assert.True(probe.Scale);
        var c = new Canvas(30, 3);
        Assert.False(c.TryScaledText(10, 2, "clip", 2, Rgb.Cyan, default));
        Assert.True(c.TryScaledText(1, 1, "Hello", 2, Rgb.Cyan, default));
        var writer = new AnsiWriter();
        Assert.Contains("\x1b]66;s=2;Hello\x1b\\", writer.Render(c));
        Assert.Empty(writer.Render(c));
        c.Occlude(new(4, 2, 1, 1));
        Assert.Contains("Hello", writer.Render(c));
        Assert.Equal(20, writer.Stats.ChangedCells);
    }
}
