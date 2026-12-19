using Masrah.Testing;
using System.Numerics;

namespace Masrah.Tests;

public class FrameBudgetTests
{
    [Fact]
    public void TableCacheIsBoundedAndInvalidationRefreshesTextAndSemantics()
    {
        var reads = 0;
        var table = new Table("records", 100000, [new("name", Track.Fill())], (r, c) => $"{r}:{++reads}").CacheRows(3);
        var test = StageTest.Create(f => f.Render(table)).WithSize(20, 4);
        test.ExpectIdle(); Assert.Equal(3, reads);
        test.Key(ConsoleKey.DownArrow); Assert.Equal(3, reads);
        test.Key(ConsoleKey.End); Assert.Equal(6, reads);
        test.Key(ConsoleKey.Home); Assert.Equal(9, reads);
        table.InvalidateRows(); test.Render();
        test.GetByRole(Role.Row, "0:10").ExpectVisible();
    }
    [Fact]
    public void FastFillMatchesIndividualWritesWithClippingWidePairsAndLinks()
    {
        var rng = new Random(31);
        var a = new Canvas(80, 9); var b = new Canvas(80, 9);
        for (var trial = 0; trial < 100; trial++)
        {
            var clip = new Rect(rng.Next(20), rng.Next(4), rng.Next(8, 70), rng.Next(2, 8));
            var area = new Rect(rng.Next(-4, 20), 1, rng.Next(8, 70), 8);
            foreach (var canvas in new[] { a, b })
            {
                canvas.Text(0, 4, new string('大', 40), Rgb.White, CellStyle.Bold, link: "https://example.com");
                canvas.PushClip(clip);
            }
            a.Fill(area.X, area.Y, area.Width, area.Height, Rgb.Cyan, '#', Rgb.Purple);
            for (var y = area.Y; y < area.Bottom; y++) for (var x = area.X; x < area.Right; x++) b.Set(x, y, '#', Rgb.Purple, Rgb.Cyan);
            a.PopClip(); b.PopClip();
            Assert.True(a.Cells.AsSpan().SequenceEqual(b.Cells));
        }
    }
    [Fact]
    public void TrueColorPreservesEveryByteAndEveryQuadrantPartition()
    {
        var canvas = new Canvas(256, 1);
        for (var i = 0; i < 256; i++) canvas.Set(i, 0, '#', new((byte)i, (byte)(255 - i), (byte)i));
        var output = new AnsiWriter().Snapshot(canvas);
        for (var i = 0; i < 256; i++) Assert.Contains($"\x1b[38;2;{i};{255 - i};{i}m", output, StringComparison.Ordinal);
        var pixels = new PixelSurface(16, 1);
        for (var mask = 0; mask < 16; mask++) for (var i = 0; i < 8; i++)
            pixels.Row(i / 2)[mask * 2 + i % 2] = (mask & (1 << (i / 4 * 2 + i % 2))) == 0 ? Vector3.UnitX : Vector3.UnitY;
        pixels.Present(canvas, 0, 0, Rgb.Black);
        for (var mask = 0; mask < 16; mask++)
        {
            var c = canvas[mask, 0];
            var symbol = " ▘▝▀▖▌▞▛▗▚▐▜▄▙▟█".IndexOf(c.Glyph);
            for (var bit = 0; bit < 4; bit++)
            {
                var color = (symbol & 1 << bit) != 0 ? c.Foreground : c.Background;
                Assert.Equal((mask & 1 << bit) != 0 ? 254 : 0, color.G);
            }
        }
    }
}
