using Masrah.Examples;
using Masrah.Playground;

namespace Masrah.Tests;

public sealed class AnimatedPaletteTests
{
    [Theory]
    [InlineData(Quality.Medium)]
    [InlineData(Quality.High)]
    public void CircuitCityKeepsOneNavyBackgroundAcrossTilesAsTurbinesTurn(Quality level)
    {
        var cell = new CellPixels(9, 21);
        var stage = Stage.Create().WithDisplay(new(CellSize: cell)).WithAdaptiveQuality(o => o.Level = level)
            .AddScene<CircuitCity>();
        var writer = new AnsiWriter { ImagePixels = cell };
        var navy = Rgb.Hex(0x081c38);
        for (int tick = 0; tick < 8; tick++)
        {
            var view = stage.RenderAt(269, 70, TimeSpan.FromSeconds(tick / 30d), nativeImages: true);
            Assert.Equal(2, view.Images.Count);
            var wire = writer.Render(view);
            // Only the left tile contains moving blades. Its top row must
            // still match the stationary right tile on every decoded frame.
            Assert.Equal(tick == 0 ? 2 : 1, writer.Stats.ImagesSent);
            var left = Row(wire, view.Images[0].Columns * cell.Width, 0);
            Assert.True(left.AsSpan().IndexOfAnyExcept(navy) < 0);
            if (tick != 0) continue;
            int last = wire.LastIndexOf("q\"1;1;", StringComparison.Ordinal);
            var right = Row(wire[last..], view.Images[1].Columns * cell.Width, 0);
            Assert.True(right.AsSpan().IndexOfAnyExcept(navy) < 0);
        }
    }

    [Theory]
    [InlineData(Quality.Low)]
    [InlineData(Quality.Medium)]
    [InlineData(Quality.High)]
    [InlineData(Quality.Native)]
    public void MotionInAcreHarborCannotRecolorTheSunButChangingTheLightCan(Quality level)
    {
        var cell = new CellPixels(9, 21);
        var stage = new Acre(AcreStop.Port).Create().WithDisplay(new(CellSize: cell));
        stage.Quality.Mode = level;
        var writer = new AnsiWriter { ImagePixels = cell };
        const int columns = 80, rows = 26;
        int width = columns * cell.Width, height = (rows - 2) * cell.Height;
        (Rgb[] Sky, Rgb[] Water) Render(int tick, params InputEvent[] events)
        {
            var view = stage.RenderAt(columns, rows, TimeSpan.FromSeconds(tick / 30d), events, nativeImages: true);
            var wire = writer.Render(view);
            Assert.Equal(1, writer.Stats.ImagesSent);
            // Across the sun's rim, below the flock and above the moving beam.
            var sky = Row(wire, width, height * 42 / 180);
            return (sky[(width * 51 / 320)..(width * 117 / 320)], Row(wire, width, height * 143 / 180));
        }

        var first = Render(0);
        Assert.True(first.Sky.Distinct().Count() > 2);
        bool moved = false;
        for (int i = 1; i <= 12; i++)
        {
            var next = Render(i);
            Assert.True(first.Sky.SequenceEqual(next.Sky), $"Unchanged sky shimmered at tick {i}.");
            moved |= !first.Water.SequenceEqual(next.Water);
        }
        Assert.True(moved);
        var moon = Render(13, new KeyInput(ConsoleKey.N, 'n'));
        Assert.True(moon.Sky.Average(p => p.R) < first.Sky.Average(p => p.R) - 70);
        Assert.True(moon.Sky.SequenceEqual(Render(14).Sky));
        var sunset = Render(15, new KeyInput(ConsoleKey.N, 'n'));
        Assert.True(sunset.Sky.Average(p => p.R) > moon.Sky.Average(p => p.R) + 70);
    }

    [Fact]
    public void ASlowFadeCannotGetStuckOnTheInitialPalette()
    {
        var cell = new CellPixels(9, 18);
        var grid = new ImageTiles(24, 8, new(2, 4), cell, ImageProtocol.Sixel);
        var surface = new PixelSurface(grid.SurfaceColumns, grid.SurfaceRows);
        var canvas = new Canvas(24, 8) { NativeImages = true };
        var writer = new AnsiWriter { ImagePixels = cell };
        for (int red = 240; red >= 20; red -= 4)
        {
            for (int y = 0; y < surface.Height; y++)
            for (int x = 0; x < surface.Width; x++)
                surface.SetPixel(x, y, new((byte)red, (byte)(x * 5), (byte)(y * 8)));
            canvas.Clear(default);
            grid.Capture(surface);
            grid.Present(canvas);
            var row = Row(writer.Render(canvas), 24 * cell.Width, 65);
            Assert.InRange(Math.Abs(row.Average(p => p.R) - red), 0, 25);
        }
    }

    // Read one scanline from the emitted Sixel data, including color registers,
    // six-row bit planes and repeat runs. Palette order alone isn't observable.
    private static Rgb[] Row(string wire, int width, int y)
    {
        const string header = "q\"1;1;";
        int pos = wire.IndexOf(header, StringComparison.Ordinal);
        Assert.True(pos >= 0);
        pos += header.Length;
        int Number()
        {
            int value = 0;
            while (char.IsAsciiDigit(wire[pos])) value = value * 10 + wire[pos++] - '0';
            return value;
        }
        byte Channel() { pos++; return (byte)((Number() * 255 + 50) / 100); }
        Assert.Equal(width, Number());
        pos++;
        Assert.True(y < Number());
        var result = new Rgb[width];
        Span<Rgb> colors = stackalloc Rgb[256];
        int x = 0, band = 0, color = 0;
        while (wire[pos] != '\x1b' && band <= y)
        {
            char c = wire[pos++];
            if (c == '#')
            {
                color = Number();
                if (wire[pos] == ';')
                {
                    pos++;
                    Assert.Equal(2, Number());
                    colors[color] = new(Channel(), Channel(), Channel());
                }
                continue;
            }
            if (c == '$') { x = 0; continue; }
            if (c == '-') { x = 0; band += 6; continue; }
            int run = 1;
            if (c == '!') { run = Number(); c = wire[pos++]; }
            if (y - band < 6 && ((c - '?') & (1 << (y - band))) != 0) result.AsSpan(x, run).Fill(colors[color]);
            x += run;
        }
        return result;
    }
}
