namespace Masrah.Tests;

public class DisplayPolicyTests
{
    [Fact]
    public void StylesAndLinkStayWithTheirLogicalTextAndTheCursorStaysVisible()
    {
        var canvas = new Canvas(24, 1) { TextTransform = Globalization.Bidi.ForTerminal };
        canvas.Clear(default);
        var line = Globalization.Bidi.DrawRuns(canvas, canvas.Bounds,
        [
            new("مرحبا ", Rgb.White), new("", Rgb.Purple),
            new("12:34", Rgb.Cyan, CellStyle.Bold, "https://example.org/t/754"), new(" שלום", Rgb.White)
        ]);
        int at = canvas.ToPlainText().IndexOf("12:34", StringComparison.Ordinal);
        Assert.True(at >= 0);
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal("https://example.org/t/754", canvas[at+i,0].Link);
            Assert.Equal(CellStyle.Bold, canvas[at+i,0].Style);
        }
        foreach (var cluster in line.Clusters)
        {
            var origin = line.FieldOrigin(5,cluster.LogicalIndex,true);
            Assert.InRange(origin + cluster.Column, 0, 4);
            Assert.Equal(cluster.LogicalIndex, line.HitTest(cluster.Column));
        }
        Assert.NotNull(canvas.TextTransform);
    }

    [Fact]
    public async Task IdleWakeCoalescesAndCancellationInterruptsTheWait()
    {
        using var wait = new FrameWait();
        var pacer = new FramePacer(30);
        wait.Wake(); wait.Wake();
        var pending = wait.WaitAsync(pacer,0,false);
        Assert.True(pending.IsCompletedSuccessfully);
        await pending;
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait.WaitAsync(pacer,0,false,cancellation.Token).AsTask());
    }

    [Fact]
    public void UnpaddedThumbnailSamplesBothEndsWhenDimensionsRoundDown()
    {
        var data = new byte[15];
        data[0] = data[^1] = 255;
        var pixel = new RgbImage(5,1,data).Fit(1,1).GetPixel(0,0);
        Assert.True(pixel.R > 0 && pixel.B > 0);
    }

    [Fact]
    public void MixedRunsPreserveNumbersAndMapGraphemeHits()
    {
        const string logical = "مرحبا 12:34 אבְג 🎬";
        var line = Globalization.Bidi.Layout(logical);
        Assert.Contains("12:34", string.Concat(line.Clusters.Select(c => c.Text)));
        Assert.Equal(logical.IndexOf('ב'), line.HitTest(line.ColumnAt(logical.IndexOf('ְ'))));
        Assert.Equal(logical.Length - 2, line.HitTest(line.ColumnAt(logical.Length - 1) + 1));
        if (Globalization.Bidi.Available) Assert.True(line.ColumnAt(0) > line.ColumnAt(1));
    }

    [Theory]
    [InlineData(513, 72, 512, 72)]
    [InlineData(91, 200, 90, 200)]
    [InlineData(1025, 300, 1024, 256)]
    [InlineData(int.MaxValue, int.MaxValue, 262144, 1)]
    [InlineData(int.MinValue, -1, 1, 1)]
    public void LiveBuffersRespectBudget(int columns, int rows, int width, int height)
    {
        Assert.Equal((width, height), new Viewport(262144).Measure(columns, rows));
        Assert.Equal((400, 160), Viewport.Default.Measure(1025, 300));
    }

    [Fact]
    public void PortraitFitKeepsContentWithoutMatte()
    {
        var image = new RgbImage(90, 160, new byte[90 * 160 * 3]);
        var fitted = image.Fit(320, 180);
        Assert.Equal((101, 180), (fitted.Width, fitted.Height));
        Assert.Same(fitted, image.Fit(320, 180));
        Assert.Equal(320, image.Resize(320, 180).Width);
    }

    [Fact]
    public void TransportLimitsApplyBeforeCentering()
    {
        var area = new Rect(10, 20, 400, 200);
        Assert.Equal(new Rect(108, 69, 204, 102), ImageGeometry.Fit(area, 1, 1, ImageProtocol.Sixel, new(10, 20)));
        Assert.Equal(area, ImageGeometry.Fit(area, 1, 1));
        Assert.Equal(area, ImageGeometry.Fit(area, 1, 1, ImageProtocol.Kitty, new(10, 20)));
    }
}
