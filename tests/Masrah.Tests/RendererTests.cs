using System.Numerics;
using System.Text;
using Masrah.Imaging.Stb;

namespace Masrah.Tests;

public class RendererTests
{
    [Theory]
    [InlineData(ColorMode.TrueColor, "38;2;")]
    [InlineData(ColorMode.Ansi256, "38;5;")]
    [InlineData(ColorMode.Ansi16, "\x1b[97m")]
    public void OneCellDiffDoesNotRepaintTheWorld(ColorMode colors, string sequence)
    {
        var writer = new AnsiWriter(colors, synchronizedUpdates: true);
        var c = new Canvas(80, 24);
        c.Text(7, 3, "Testing", Rgb.Cyan);
        var first = writer.Render(c);
        Assert.Equal(80 * 24, writer.Stats.ChangedCells);
        Assert.StartsWith(AnsiWriter.BeginFrame, first, StringComparison.Ordinal);
        Assert.EndsWith(AnsiWriter.EndFrame, first, StringComparison.Ordinal);
        Assert.True(writer.RenderUtf8(c).IsEmpty);
        c.Set(10, 4, '★', Rgb.White);
        var diff = writer.Render(c);
        Assert.Equal(Encoding.UTF8.GetByteCount(diff), writer.Stats.BytesWritten);
        Assert.Contains(sequence, diff, StringComparison.Ordinal);
        Assert.Contains("\x1b[5;11H", diff, StringComparison.Ordinal);
        Assert.DoesNotContain("Testing", diff);
        Assert.DoesNotContain("\x1b[2J", diff, StringComparison.Ordinal);
        Assert.Equal(1, writer.Stats.ChangedCells);
        Assert.True(writer.Damage[4 * 80 + 10]);
        Assert.True(writer.RenderUtf8(c).IsEmpty);
        writer.Invalidate();
        Assert.Contains("\x1b[2J", writer.Render(c), StringComparison.Ordinal);
        Assert.Equal(80 * 24, writer.Stats.ChangedCells);
        Assert.Contains("\x1b[2J", writer.Render(new Canvas(24, 80)), StringComparison.Ordinal);
    }

    [Fact]
    public void HyperlinksCannotEscapeTheTextRun()
    {
        var c = new Canvas(40, 2);
        c.Text(0, 0, "Link", Rgb.White, link: "https://example.org/");
        c.Text(0, 1, "Bad\x1b[2J\u202e", Rgb.White, link: "https://example.org/\u001b\\");
        var ansi = new AnsiWriter(hyperlinks: true).Snapshot(c);
        Assert.Contains("\x1b]8;;https://example.org/\x1b\\Link", ansi, StringComparison.Ordinal);
        Assert.Equal(2, ansi.Split("\x1b]8;;https://", StringSplitOptions.None).Length);
        Assert.DoesNotContain("\x1b[2J", ansi, StringComparison.Ordinal);
        Assert.DoesNotContain('\u202e', ansi);
        Assert.DoesNotContain('\x1b', new AnsiWriter(ColorMode.None).Snapshot(c));
    }

    [Fact]
    public void ClipsRestoreAfterExceptionsAndConstrainHitsAndWideGlyphs()
    {
        var c = new Canvas(8, 5);
        c.Register(c.Bounds, "bottom");
        Assert.Throws<InvalidOperationException>(() => c.Clipped(new Rect(3, 1, 3, 2), layer =>
        {
            layer.Text(3, 1, "日本", Rgb.White);
            layer.Register(layer.Bounds, "top", 7);
            throw new InvalidOperationException();
        }));
        Assert.Equal(c.Bounds, c.Clip);
        Assert.Equal("top", c.HitTest(4, 1, out var index));
        Assert.Equal(7, index);
        Assert.Equal("bottom", c.HitTest(6, 1, out _));
        Assert.Equal(' ', c[5, 1].Glyph);
        Assert.True(c[4, 1].IsContinuation);
        Assert.Equal(8, DisplayText.Width(c.ToPlainText().Split('\n')[1]));
    }

    [Fact]
    public void NativePlacementsAreProtectedIndependentlyAndRepaintOnRemoval()
    {
        var w = new AnsiWriter { ImagePixels = new CellPixels(4, 8) };
        var c = new Canvas(40, 10) { NativeImages = true };
        var one = new RgbImage(1, 1, [255, 14, 55]);
        var two = new RgbImage(1, 1, [12, 34, 56]);
        var left = new Rect(1, 1, 10, 5);
        var right = new Rect(20, 2, 12, 6);
        c.Image(left, one);
        c.Image(right, two);
        var ansi = w.Render(c);
        Assert.Equal(2, w.Stats.ImagesSent);
        Assert.Contains("\x1bP0;1;0q\"1;1;40;40", ansi, StringComparison.Ordinal);
        Assert.Contains("\x1bP0;1;0q\"1;1;48;48", ansi, StringComparison.Ordinal);
        Assert.DoesNotContain("\x1bP", w.Snapshot(c), StringComparison.Ordinal);
        c.Text(2, 2, "hidden", Rgb.White);
        Assert.Empty(w.Render(c));
        c.Images.RemoveAt(0);
        Assert.Contains("hidden", w.Render(c));
        Assert.Equal(left.Width * left.Height, w.Stats.ChangedCells);
        Assert.Equal(0, w.Stats.ImagesSent);
        w.ImagePixels = new CellPixels(8, 16);
        Assert.Contains("q\"1;1;96;96", w.Render(c));
        Assert.Single(c.Images);
        var other = new Rect(24, 4, 5, 4);
        c.Image(other, one);
        Assert.Equal(other, Assert.Single(c.Images).Bounds);
        w.Render(c);
        Assert.Equal(1, w.Stats.ImagesSent);
        c.Dim(c.Bounds, 0.5);
        Assert.Empty(c.Images);
        Assert.NotEmpty(w.Render(c));
    }

    [Fact]
    public void ImageScalingRetainsAspectAndDoesNotAliasMutableInput()
    {
        byte[] data = [255, 0, 0, 0, 255, 0];
        var image = new RgbImage(2, 1, data);
        Array.Clear(data);
        var contained = image.Resize(12, 12, ImageFit.Contain, Rgb.Cyan);
        Assert.Equal(Rgb.Cyan, contained.GetPixel(0, 0));
        Assert.Equal((byte)255, contained.GetPixel(0, 5).R);
        Assert.NotEqual(Rgb.Cyan, image.Cover(12, 12).GetPixel(0, 0));
        var encoder = new SixelEncoder();
        var encoded = encoder.Encode(image, 24, 11);
        Assert.Same(encoded, encoder.Encode(image, 24, 11));
        Assert.NotEqual(encoded, encoder.Encode(image, 24, 11, cornerRadius: 4));
        Assert.NotEqual(encoded, encoder.Encode(image, 24, 11, fit: ImageFit.Contain));
        Assert.EndsWith("\x1b\\", encoded, StringComparison.Ordinal);
    }

    [Fact]
    public void DecodingIsOptionalAndInvalidInputIsRejected()
    {
        Assert.Null(StbImage.TryDecode([1, 2, 3]));
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAIAAAB7QOjdAAAAD0lEQVR4nGP4z8DA8J8BAAf/Af8Bf4mnAAAAAElFTkSuQmCC");
        var decoded = StbImage.TryDecode(png);
        Assert.NotNull(decoded);
        Assert.Equal(new byte[] { 255, 0, 0, 0, 255, 0 }, decoded.Pixels.ToArray());
    }

    [Theory]
    [InlineData(PixelMode.Quadrants, '▌')]
    [InlineData(PixelMode.HalfBlocks, ' ')]
    [InlineData(PixelMode.Braille, '⡇')]
    [InlineData(PixelMode.Ascii, '*')]
    public void SamePixelBufferCanTargetDifferentRenderers(PixelMode mode, char expected)
    {
        var surface = new PixelSurface(1, 1);
        for (var y = 0; y < 4; y++) surface.SetPixel(0, y, Rgb.White);
        var canvas = new Canvas(1, 1);
        surface.Present(canvas, 0, 0, Rgb.Black, mode);
        Assert.Equal(expected, canvas[0, 0].Glyph);
        surface.Depth[1] = 0;
        surface.Glow(1.5f, 0.5f, Vector3.One, 1, 1, depth: 4);
        Assert.Equal(Vector3.Zero, surface.Pixels[1]);
        surface.Clear(Vector3.Zero);
        Assert.True(float.IsPositiveInfinity(surface.Depth[1]));
    }

    [Fact]
    public void UnicodeEditingAndMouseColumnsStayOnGraphemeBoundaries()
    {
        var field = new TextField();
        field.Set("e\u0301日🍿!");
        field.MoveToColumn(0, 3);
        field.Handle(new(ConsoleKey.Delete), 0);
        Assert.Equal("e\u0301日!", field.Text);
        field.Handle(new(ConsoleKey.LeftArrow), 0);
        field.Handle(new(ConsoleKey.Backspace), 0);
        Assert.Equal("日!", field.Text);
        Assert.Equal(0, field.Cursor);
    }

    [Fact]
    public void TracksResolveGapsAndWeightsWithoutOverflowingTheViewport()
    {
        for (var size = 0; size < 100; size++)
        {
            var bounds = new Rect(5, 8, size, 27);
            var panes = new Rect[4];
            bounds.Split([10, Track.Fill(2), Track.Fill(3), 4], panes, horizontal: true, gap: 2);
            Assert.Equal(bounds.Right, panes[^1].Right);
            Assert.All(panes, area => Assert.InRange(area.Width, 0, size));
            for (var i = 1; i < panes.Length; i++) Assert.True(panes[i].X >= panes[i - 1].Right);
        }
    }
}
