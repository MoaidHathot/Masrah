using Masrah.Imaging.Stb;

namespace Masrah.Tests;

public sealed class ImageTileTests
{
    [Theory]
    [InlineData(1, 1, 6, 25)]
    [InlineData(3, 2, 8, 13)]
    [InlineData(2, 4, 9, 21)]
    [InlineData(7, 11, 23, 21)]
    [InlineData(12, 3, 12, 5)]
    [InlineData(3, 5, 17, 5)]
    public void ScaledBandsMatchExplicitNearestPixelsAcrossFractionalRuns(int w, int h, int width, int height)
    {
        var data = new byte[w * h * 3];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++) data[(y * w + x) * 3 + ((x + y) % 2)] = 255;
        var image = new RgbImage(w, h, data);
        var encoder = new SixelEncoder();
        var expanded = image.Resize(width, height, ImageFit.FastStretch);
        var expected = encoder.Encode(expanded, width, height);
        Assert.Equal(expected, encoder.Encode(image, width, height, fit: ImageFit.FastStretch));
        Assert.Equal(encoder.Encode(expanded, width, height, cornerRadius: 1),
            encoder.Encode(image, width, height, cornerRadius: 1, fit: ImageFit.FastStretch));
    }

    [Theory]
    [InlineData(ImageProtocol.Sixel)]
    [InlineData(ImageProtocol.ITerm2)]
    [InlineData(ImageProtocol.Kitty)]
    public void ALocalChangeTransmitsOneTileAndIgnoresPadding(ImageProtocol protocol)
    {
        var cell = new CellPixels(9, 21);
        var grid = new ImageTiles(7, 5, new(3, 7), cell, protocol, tileColumns: 4, tileRows: 3);
        var surface = new PixelSurface(grid.SurfaceColumns, grid.SurfaceRows);
        var canvas = new Canvas(11, 9) { NativeImages = true };
        var writer = new AnsiWriter { Protocol = protocol, ImagePixels = cell };
        string Present()
        {
            canvas.Clear(default);
            grid.Present(canvas, 2, 1);
            return writer.Render(canvas);
        }
        Assert.Equal(4, grid.Capture(surface));
        var initial = Present();
        Assert.Equal(4, writer.Stats.ImagesSent);
        var first = canvas.Images.ToArray();
        surface.SetPixel(21, 35, Rgb.Cyan); // outside the 21 x 35 sample area
        Assert.Equal(0, grid.Capture(surface));
        Assert.Empty(Present());
        surface.SetPixel(20, 34, Rgb.White);
        Assert.Equal(1, grid.Capture(surface));
        var patch = Present();
        Assert.Equal(1, writer.Stats.ImagesSent);
        Assert.Equal(6, writer.Stats.ChangedCells);
        Assert.True(patch.Length < initial.Length);
        Assert.Equal(first[..3], canvas.Images.Take(3));
        var last = canvas.Images[^1];
        Assert.Equal(new Rect(6, 4, 3, 2), last.Bounds);
        Assert.Equal(Rgb.Black, first[^1].Image.GetPixel(8, 13));
        Assert.Equal(Rgb.White, last.Image.GetPixel(8, 13));
        if (protocol == ImageProtocol.Sixel) Assert.Contains("q\"1;1;27;42", patch);
        else if (protocol == ImageProtocol.Kitty)
        {
            Assert.Contains("a=d,d=I", patch);
            Assert.Contains("s=9,v=14,c=3,r=2,", patch);
            Assert.Contains(Convert.ToBase64String(last.Image.Pixels), patch);
        }
        else
        {
            var png = Convert.FromBase64String(patch.Split("width=3;height=2:")[1].Split('\a')[0]);
            var decoded = StbImage.TryDecode(png)!;
            Assert.Equal((9, 14), (decoded.Width, decoded.Height));
            Assert.True(decoded.Pixels.SequenceEqual(last.Image.Pixels));
        }
        Assert.Empty(Present());
    }
}
