namespace Masrah.Tests;

public class InlineAndRasterTests
{
    [Theory]
    [InlineData(ColorMode.Ansi16, "\x1b[91m\x1b[104m")]
    [InlineData(ColorMode.Ansi256, "\x1b[38;5;196m\x1b[48;5;21m")]
    [InlineData(ColorMode.TrueColor, "\x1b[38;2;255;0;0m\x1b[48;2;0;0;255m")]
    public void ScrollbackAndFullscreenUseTheSameForegroundAndBackground(ColorMode mode, string codes)
    {
        var red = Rgb.Hex(0xff0000);
        var blue = Rgb.Hex(0x0000ff);
        var span = new AnsiText(mode).Style("café 界", red, CellStyle.Bold, blue);
        Assert.Equal("\x1b[1m" + codes + "café 界\x1b[0m", span);
        var canvas = new Canvas(1, 1);
        canvas.Set(0, 0, 'X', red, blue);
        Assert.Contains(codes + "X", new AnsiWriter(mode).Render(canvas), StringComparison.Ordinal);
    }

    [Fact]
    public void PlainAndRedirectedSpansHaveNoAnsiAndStyledTextCannotInjectControls()
    {
        var display = new TerminalCapabilities(ColorMode.TrueColor, true, false, true, false);
        const string input = "مرحبا\r\n\u202e\x1b[2J\a";
        const string plain = "مرحبا\n[2J";
        foreach (var ansi in new[] { new AnsiText(ColorMode.None), new AnsiText(display, true), new AnsiText(display with { Interactive = false }) })
            Assert.Equal(plain, ansi.Style(input, Rgb.White, CellStyle.Bold, Rgb.Black));
        var live = new AnsiText(display);
        Assert.Equal("\x1b[2m\x1b[3m\x1b[4m" + plain + "\x1b[0m",
            live.Style(input, style: CellStyle.Dim | CellStyle.Italic | CellStyle.Underline));
        Assert.Equal(plain, live.Style(input));
        Assert.Empty(live.Style("", Rgb.White));
    }

    [Fact]
    public void WideRowsMatchColorRoundingAcrossVectorLanesAndScalarTails()
    {
        var surface = new PixelSurface(134, 1);
        for (int i = 0; i < surface.Pixels.Length; i++)
            surface.Pixels[i] = new((i % 256 + .5f) / 255f, (i - 117f) / 701, (265 - i % 268) / 255f);
        var image = RgbImage.FromSurface(surface, new Rect(1, 0, 265, surface.Height));
        for (int y = 0; y < image.Height; y++)
        for (int x = 0; x < image.Width; x++)
            Assert.Equal(Rgb.FromVector(surface.Row(y)[x + 1]), image.GetPixel(x, y));
    }

    [Fact]
    public void SurfaceCapturePreservesIndividualSamplesAndOddPixelBounds()
    {
        var s = new PixelSurface(3, 2);
        s.SetPixel(1, 2, Rgb.Hex(0x112345));
        s.SetPixel(3, 6, Rgb.Hex(0x468acf));
        var image = RgbImage.FromSurface(s, new Rect(1, 2, 3, 5));
        s.Clear(default);
        Assert.Equal((3, 5), (image.Width, image.Height));
        Assert.Equal(Rgb.Hex(0x112345), image.GetPixel(0, 0));
        Assert.Equal(Rgb.Black, image.GetPixel(1, 0));
        Assert.Equal(Rgb.Hex(0x468acf), image.GetPixel(2, 4));
        Assert.Equal(6 * 8 * 3, RgbImage.FromSurface(s).Pixels.Length);
        Assert.Throws<ArgumentOutOfRangeException>(() => RgbImage.FromSurface(s, new Rect(0, 4, 3, 5)));
        Assert.Throws<ArgumentOutOfRangeException>(() => RgbImage.FromSurface(s, new Rect(int.MaxValue, 0, 3, 5)));
    }
}
