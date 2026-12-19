using System.Numerics;
using Masrah.Export;

namespace Masrah.Tests;

public class SextantTests
{
    [Fact]
    public void EveryUnicodeSextantUsesOneCellAndRoundTripsItsBits()
    {
        for (var bits = 0; bits < 64; bits++)
        {
            var glyph = Sextants.Glyph(bits);
            Assert.Equal(1, DisplayText.Width(glyph));
            Assert.Equal(bits, Sextants.Mask(glyph));
        }
        Assert.Equal("🬀", Sextants.Glyph(1));
        Assert.Equal("▌", Sextants.Glyph(21));
        var pixel = new PixelSurface(1, 1); pixel.Pixels[0] = Vector3.One;
        var c = new Canvas(4, 1); c.Text(0, 0, "大", Rgb.White);
        pixel.Present(c, 1, 0, Rgb.Black, PixelMode.Sextants);
        Assert.Equal(Sextants.Glyph(1), c[1, 0].Cluster);
        Assert.Contains(Sextants.Glyph(1), new AnsiWriter().Render(c));
        Assert.True(c.Raster().GetPixel(6, 0).R > 100);
        c.Ascii = true; pixel.Present(c, 1, 0, Rgb.Black, PixelMode.Sextants);
        Assert.Null(c[1, 0].Cluster);
    }
    [Fact]
    public void SharedEdgesFormJunctionsRegardlessOfOrderAndPanelFill()
    {
        var canvas = new Canvas(9, 5) { MergeBorders = true };
        foreach (var x in new[] { 4, 0 }) foreach (var y in new[] { 0, 2 }) canvas.Box(new(x, y, 5, 3), Rgb.Cyan, Rgb.Black, BoxStyle.Square);
        Assert.Equal('┬', canvas[4, 0].Glyph); Assert.Equal('┴', canvas[4, 4].Glyph);
        Assert.Equal('┼', canvas[4, 2].Glyph); Assert.Equal('├', canvas[0, 2].Glyph);
        canvas.Ascii = true; canvas.JoinedBox(new(0, 0, 5, 3), Rgb.White);
        Assert.Equal('+', canvas[4, 2].Glyph);
    }
}
