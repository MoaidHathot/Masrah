using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace Masrah.Tests;

public class EngineTests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(65, 24)]
    [InlineData(121, 43)]
    public void ParallelShadersMatchOrderedShadersAcrossReusedSurfaces(int columns, int rows)
    {
        var ordered = new PixelSurface(columns, rows);
        var parallel = new PixelSurface(columns, rows);
        var mouse = new Vector2(23, 15);
        var calls = new int[ordered.Pixels.Length];
        static Rgb Paint(Pixel p) => Rgb.FromVector(new Vector3(p.UV, p.Time / 4) * 0.5f + p.Under * 0.25f +
            new Vector3(p.Mouse / p.Resolution, 0) * 0.1f);
        for (var pass = 0; pass < 4; pass++)
        {
            var next = 0;
            ordered.Shader(p =>
            {
                var i = next++;
                var uv = new Vector2(i % ordered.Width + 0.5f, i / ordered.Width + 0.5f) / p.Resolution;
                if (p.UV != uv) throw new InvalidOperationException("Shader must visit pixels in row order");
                return Paint(p);
            }, pass, mouse);
            parallel.ParallelShader(p =>
            {
                var xy = p.UV * p.Resolution;
                Interlocked.Increment(ref calls[(int)xy.Y * parallel.Width + (int)xy.X]);
                return Paint(p);
            }, pass, mouse);
            Assert.Equal(ordered.Pixels.Length, next);
            Assert.True(ordered.Pixels.AsSpan().SequenceEqual(parallel.Pixels));
        }
        Assert.All(calls, n => Assert.Equal(4, n));
    }

    [Fact]
    public void ShaderFailureReturnsToOwnerAndSurfaceCanBeReused()
    {
        var surface = new PixelSurface(111, 41);
        var error = new InvalidOperationException("shader failure");
        var caught = Assert.Throws<InvalidOperationException>(() => surface.ParallelShader(p =>
            p.UV.Y > 0.45f ? throw error : Rgb.White));
        Assert.Same(error, caught);
        surface.ParallelShader(static _ => Rgb.Cyan);
        Assert.All(surface.Pixels, p => Assert.Equal(Rgb.Cyan.ToVector(), p));
    }

    [Fact]
    public void ShaderOnFrameReceivesLocalMouseAndClockAndFinishesBeforeOverlays()
    {
        var app = Stage.Create().Draw(frame =>
        {
            var background = frame.Theme.Background.ToVector();
            frame.ParallelShader(new Rect(4, 2, 100, 27), p =>
                p.Time == 1.5f && p.Mouse == new Vector2(6, 16) && p.Under == background ? Rgb.White : Rgb.Black);
            frame.Canvas.Set(9, 6, 'x', Rgb.Cyan);
        });
        var canvas = app.RenderAt(110, 30, TimeSpan.FromSeconds(1.5), [new MouseInput(MouseKind.Move, 3, 7, 6)]);
        Assert.Equal('x', canvas[9, 6].Glyph);
        Assert.Equal(new Rgb(254, 254, 254), canvas[103, 28].Background);
        Assert.Equal(app.Theme.Background, canvas[104, 28].Background);
    }

    [Theory]
    [InlineData(PixelMode.Quadrants)]
    [InlineData(PixelMode.Braille)]
    [InlineData(PixelMode.HalfBlocks)]
    [InlineData(PixelMode.Ascii)]
    public void PixelPresentationClipsAndDetachesWideGlyphs(PixelMode mode)
    {
        var surface = new PixelSurface(5, 3);
        surface.Shader(p => Rgb.Lerp(Rgb.Black, Rgb.White, p.UV.X));
        var full = new Canvas(5, 3);
        surface.Present(full, 0, 0, Rgb.Black, mode);
        var target = new Canvas(4, 3);
        target.Text(0, 1, "日..", Rgb.White);
        target.Clipped(new Rect(1, 1, 2, 2), c => surface.Present(c, -2, -1, Rgb.Black, mode));
        Assert.Equal(' ', target[0, 1].Glyph);
        Assert.Equal(full[3, 2], target[1, 1]);
        Assert.Equal(full[4, 2], target[2, 1]);
        Assert.Equal('.', target[3, 1].Glyph);
        Assert.Equal(' ', target[1, 2].Glyph);
    }

    [Fact]
    public void SixelPreservesPartialBandsAndPooledScratchDoesNotLeakAcrossImages()
    {
        var red = new RgbImage(1, 1, [255, 0, 0]);
        const string expected = "\x1bP0;1;0q\"1;1;4;7#0;2;0;0;0#1;2;100;0;0#1!4~-#1!4@\x1b\\";
        var encoder = new SixelEncoder();
        var first = encoder.Encode(red, 4, 7);
        Assert.Equal(expected, first);
        Assert.Same(first, encoder.Encode(red, 4, 7));
        for (var i = 0; i < 40; i++)
            encoder.Encode(new RgbImage(1, 1, [0, (byte)i, 255]), 5, 8, cornerRadius: 1.5f);
        var again = encoder.Encode(red, 4, 7);
        Assert.NotSame(first, again);
        Assert.Equal(expected, again);
    }

    [Fact]
    public void SparseAnsiDiffResetsStylesAndTracksEveryChannelWidth()
    {
        var writer = new AnsiWriter(synchronizedUpdates: true);
        var c = new Canvas(180, 2);
        writer.RenderUtf8(c);
        c.Set(170, 0, 'a', new Rgb(0, 99, 255), new Rgb(222, 1, 33), CellStyle.Bold | CellStyle.Dim);
        c.Set(171, 0, 'b', new Rgb(0, 99, 255), new Rgb(222, 1, 33), CellStyle.Italic);
        c.Set(1, 1, '★', Rgb.White);
        var output = writer.Render(c);
        Assert.Contains("\x1b[1;171H", output, StringComparison.Ordinal);
        Assert.Contains("\x1b[38;2;0;99;255m\x1b[48;2;222;1;33ma\x1b[22m\x1b[3mb", output, StringComparison.Ordinal);
        Assert.Contains("\x1b[2;2H\x1b[23m", output, StringComparison.Ordinal);
        Assert.Equal(3, writer.Stats.ChangedCells);
        Assert.Empty(writer.Render(c));
        Assert.False(writer.Damage.Contains(true));
    }

    [Fact]
    public void NativeWriterAndStringEncoderMatchThePublishedPaletteAndRounding()
    {
        // Alpha encoder fingerprints cover a full palette, resampling,
        // fractional corners and a short final band.
        var rgb = new byte[320 * 400 * 3];
        new Random(119).NextBytes(rgb);
        var image = new RgbImage(320, 400, rgb);
        var matte = Rgb.Hex(0x8049fa);
        var encoder = new SixelEncoder();
        var full = encoder.Encode(image, 320, 400, matte, 4.75f, ImageFit.Stretch);
        Assert.Contains("#255;2;", full, StringComparison.Ordinal);
        Assert.Equal("AF4204B364184A3716CE307BA070D7DDDD804D04020A73D159B577ABA9317AC2",
            Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(full))));
        var s = encoder.Encode(image, 31, 32, matte, 4.75f, ImageFit.Stretch);
        Assert.Equal("EC1776E0DBD6CDC15B230972C90C15D5ED1D3998BAAB762ECAC898441A2CBE12",
            Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(s))));
        var c = new Canvas(31, 32) { NativeImages = true };
        c.Image(c.Bounds, image, ImageFit.Stretch, matte, 4.75f);
        var writer = new AnsiWriter { ImagePixels = new CellPixels(1, 1) };
        Assert.Contains(s, writer.Render(c), StringComparison.Ordinal);
        Assert.Empty(writer.Render(c));
        writer.Invalidate();
        Assert.Contains(s, writer.Render(c), StringComparison.Ordinal);
    }

    [Fact]
    public void HiddenDiagnosticsKeepExactHistoryWhenReadsAreSkippedOrDeferred()
    {
        var image = new RgbImage(1, 1, [8, 16, 24]);
        var stage = Stage.Create().EnableDiagnostics().Draw(f =>
        {
            f.Image(new Rect(1, 1, 3, 2), image);
            f.Canvas.Set(7, 1, (char)('A' + (int)f.Seconds), Rgb.White);
        });
        var direct = new AnsiWriter();
        for (var i = 0; i < 5; i++)
        {
            var frame = stage.RenderAt(i < 2 ? 20 : 24, 6, TimeSpan.FromSeconds(i), nativeImages: true);
            direct.RenderUtf8(frame);
            if (i is 0 or 3) continue;
            // The caller may immediately reuse the returned canvas.
            frame.Clear(Rgb.Purple);
            Assert.Equal(direct.Stats, stage.Diagnostics.Scene);
            Assert.True(direct.Damage.SequenceEqual(stage.Diagnostics.Damage));
        }
        stage.RenderAt(24, 6, TimeSpan.FromSeconds(5), nativeImages: true);
        stage.Diagnostics.ShowStats = true;
        stage.RenderAt(24, 6, TimeSpan.FromSeconds(6), nativeImages: true);
        Assert.Equal(1, stage.Diagnostics.Scene.ChangedCells);
        Assert.Equal(0, stage.Diagnostics.Scene.ImagesSent);
        Assert.True(stage.Diagnostics.Damage[31]);
        stage.Diagnostics.ShowStats = false;
        stage.RenderAt(24, 6, TimeSpan.FromSeconds(6), nativeImages: true);
        Assert.Equal(0, stage.Diagnostics.Scene.BytesWritten);
    }
}
