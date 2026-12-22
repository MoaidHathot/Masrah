using System.Collections.Concurrent;
using Masrah.Clipboard;
using Masrah.Media;
using Masrah.Testing;
using SkiaSharp;

namespace Masrah.Tests;

public class MediaTests
{
    private const string WebP = "UklGRoQAAABXRUJQVlA4WAoAAAACAAAAAwAAAwAAQU5JTQYAAAD/////AABBTk1GKAAAAAAAAAAAAAMAAAMAAGQAAAJWUDhMDwAAAC8DwAAABxD9j/4HIqL/AQBBTk1GKAAAAAAAAAAAAAMAAAMAAGQAAABWUDhMDwAAAC8DwAAABxDR//4HIqL/AQA=";

    [Fact]
    public void AnimationUsesTheCallerClockAndOnlyOneCurrentFrame()
    {
        var bytes = Convert.FromBase64String(WebP);
        var decoder = new SkiaDecoder();
        Assert.Equal(new MediaInfo(4, 4, 2), decoder.Probe(bytes));
        using var clip = new AnimationPlayer(() => decoder.Frames(bytes, new("colors", 4, 4, Rgb.White)));
        Assert.True(clip.Advance(TimeSpan.Zero));
        Assert.Equal(Rgb.Hex(0xff0000), clip.Current!.GetPixel(1, 1));
        Assert.False(clip.Advance(TimeSpan.FromMilliseconds(90)));
        Assert.True(clip.Advance(TimeSpan.FromMilliseconds(100)));
        Assert.Equal(Rgb.Hex(0x0000ff), clip.Current.GetPixel(2, 2));
        clip.Paused = true;
        Assert.False(clip.Advance(TimeSpan.FromSeconds(30)));
        clip.Paused = false;
        Assert.True(clip.Advance(TimeSpan.FromSeconds(30)));
        Assert.Equal(Rgb.Hex(0xff0000), clip.Current.GetPixel(0, 0));
    }

    [Fact]
    public void LocalVectorsAreExplicitAndRetainAspectAndContrast()
    {
        var svg = "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='5'><rect height='5' width='5'/></svg>"u8.ToArray();
        Assert.Throws<InvalidDataException>(() => new SkiaDecoder().Probe(svg));
        var decoder = new SkiaDecoder { AllowLocalSvg = true };
        var image = decoder.Decode(svg, new("logo", 200, 200, Rgb.Black));
        Assert.Equal((200, 100), (image.Width, image.Height));
        Assert.Equal(Rgb.Black, image.GetPixel(20, 25));
        Assert.True(image.GetPixel(150, 25).Luminance > .8);
        Assert.Throws<InvalidDataException>(() => decoder.Probe("<svg><image href='https://example.test/a'/></svg>"u8.ToArray()));
        Assert.Throws<InvalidDataException>(() => decoder.Decode(svg, new("giant", 15000, 15000, default)));
    }

    [Fact]
    public async Task ConcurrentRequestsPrioritizeVisibleWorkAndCancelOnlyUnusedReads()
    {
        var log = new ConcurrentQueue<string>();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var loader = new MediaPipeline(new SkiaDecoder(), new(1024), 1, 4);
        var source = Convert.FromBase64String(WebP);
        Task<RgbImage> Request(string id, MediaPriority priority, CancellationToken token = default) =>
            loader.LoadAsync(new(id, 4, 4, default), async ct =>
            {
                log.Enqueue(id);
                if (id == "first") { start.SetResult(); await release.Task.WaitAsync(ct); }
                return source;
            }, priority, token);
        var first = Request("first", MediaPriority.Visible);
        await start.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var later = Request("near", MediaPriority.Nearby);
        var visible = Request("now", MediaPriority.Background);
        using var cancel = new CancellationTokenSource();
        var join = Request("now", MediaPriority.Visible, cancel.Token);
        var obsolete = Request("obsolete", MediaPriority.Background, cancel.Token);
        cancel.Cancel();
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => join);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => obsolete);
        }
        finally { release.SetResult(); }
        await Task.WhenAll(first, later, visible);
        Assert.Same(await visible, await Request("now", MediaPriority.Visible));
        Assert.Equal(["first", "now", "near"], log);
    }

    [Fact]
    public void SharedBudgetEvictsAResolutionVariantBeforeACurrentAsset()
    {
        var shared = new ResourceBudget(100);
        var pictures = new ResourceCache<string, string>(shared);
        var rows = new ResourceCache<int, int>(shared);
        pictures.Put("source", "a", 55, Retention.Visible);
        pictures.Put("thumbnail", "b", 40, Retention.Variant);
        rows.Put(1, 1, 23);
        Assert.True(pictures.TryGet("source", out _));
        Assert.False(pictures.TryGet("thumbnail", out _));
        Assert.Equal(78, shared.Used);
        Assert.Equal(1, pictures.Stats.Evictions);
        Assert.False(rows.Put(2, 2, 60, Retention.Variant));
        Assert.True(pictures.TryGet("source", out _));
        rows.Clear(); pictures.Clear(); Assert.Equal(0, shared.Used);
    }

    [Fact]
    public void TypographyRetainsSemanticTextAndSwitchesBackForSelection()
    {
        using var fonts = new Typography();
        const string text = "Title · مسرح";
        var first = fonts.Rasterize(text, 330, 80, Rgb.White, Rgb.Black, new(Angle: 9));
        Assert.True(first.Pixels.ContainsAnyExcept((byte)0));
        Assert.Same(first, fonts.Rasterize(text, 330, 80, Rgb.White, Rgb.Black, new(Angle: 9)));
        bool select = false;
        var ui = StageTest.Create(f => fonts.Draw(f, "label", new(1, 1, 40, 3), text, selectText: select));
        ui.NativeImages = true; ui.Render();
        Assert.Single(ui.Canvas.Images); Assert.Equal(text, ui.Tree.Find("label")!.Label);
        select = true; ui.Render(); Assert.Empty(ui.Canvas.Images); ui.ExpectVisible(text);
    }

    [Fact]
    public void StructuredMathComposesFractionsRadicalsAndScriptsWithoutRunningSource()
    {
        var eq = Equation.Row(Equation.Symbol("x").Subscript(Equation.Symbol("i")), Equation.Symbol(" = "),
            Equation.Fraction(Equation.Root(Equation.Symbol("π")), Equation.Symbol("2").Power(Equation.Symbol("n"))));
        Assert.Equal("x_(i) = (sqrt(π))/(2^(n))", eq.PlainText);
        var raster = eq.Rasterize(360, 150, Rgb.White, Rgb.Black);
        Assert.True(raster.Pixels[..(raster.Pixels.Length / 2)].ContainsAnyExcept((byte)0));
        Assert.True(raster.Pixels[(raster.Pixels.Length / 2)..].ContainsAnyExcept((byte)0));
    }

    [Fact]
    public void ClipboardConversionIsExplicitAndPreservesBitmapLayout()
    {
        byte[] dib = new byte[48]; dib[0] = 40; dib[4] = 1; dib[8] = 2; dib[12] = 1; dib[14] = 24;
        dib[40] = 255; dib[46] = 255;
        var image = WindowsClipboard.Bitmap(dib);
        Assert.Equal(Rgb.Hex(0xff0000), image.GetPixel(0, 0));
        Assert.Equal(Rgb.Hex(0x0000ff), image.GetPixel(0, 1));
        var png = ClipboardContent.FromImage(image).Png!;
        Assert.Equal(new MediaInfo(1, 2), new SkiaDecoder().Probe(png));
        Assert.Throws<InvalidDataException>(() => WindowsClipboard.Bitmap(dib.AsSpan(0, 47)));
        dib[14] = 32; // BI_RGB uses a reserved fourth byte, not an alpha channel.
        Assert.Equal(Rgb.Hex(0xff0000), WindowsClipboard.Bitmap(dib).GetPixel(0, 0));
        dib[7] = 127;
        Assert.Throws<InvalidDataException>(() => WindowsClipboard.Bitmap(dib));
        Assert.Equal("First\r\nمرحبا 👋", WindowsClipboard.DecodeText(System.Text.Encoding.Unicode.GetBytes("First\r\nمرحبا 👋\0unused")));
        Assert.Equal("\e]52;c;YWJj\a", ClipboardService.TerminalCopy("abc"));
        Assert.Single(ClipboardService.FileList("# comment\nfile:///tmp/image%201.png\nhttps://example.org/test"));
    }

    [Fact]
    public void WindowsClipboardDibV5PreservesTopDownOrderAndExplicitAlpha()
    {
        var data = new byte[132];
        void Put(int offset, int value) => System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset), value);
        Put(0, 124); Put(4, 1); Put(8, -2); data[12] = 1; data[14] = 32;
        Put(16, 3); Put(40, 0xff0000); Put(44, 0xff00); Put(48, 0xff); Put(52, unchecked((int)0xff000000));
        data[124] = 255; data[127] = 128; data[130] = 255; data[131] = 255;
        using var bitmap = SKBitmap.Decode(ClipboardContent.FromImage(WindowsClipboard.Bitmap(data)).Png!);
        Assert.Equal(new SKColor(0, 0, 255, 128), bitmap.GetPixel(0, 0));
        Assert.Equal(SKColors.Red, bitmap.GetPixel(0, 1));
    }

    [Fact]
    public async Task LocalRenderAdaptersUseRealPageMetadataAndDiagramPixelsWhenConfigured()
    {
        var adapters = new DiagramRenderers();
        var size = new MediaRequest("diagram", 300, 300, Rgb.White);
        Assert.Throws<NotSupportedException>(() => { _ = adapters.RenderAsync("unknown", "nothing", size); });
        if (Environment.GetEnvironmentVariable("MASRAH_TEST_D2") is { } d2)
        {
            var diagram = await adapters.D2(d2).RenderAsync("d2", "Source -> Sink", size);
            Assert.True(diagram.Width > 60 && diagram.Pixels.ContainsAnyExcept((byte)255));
        }
        if (Environment.GetEnvironmentVariable("MASRAH_TEST_POPPLER") is not { } tools) return;
        using var bytes = new MemoryStream();
        using (var pdf = SKDocument.CreatePdf(bytes))
        {
            using var face = SKTypeface.FromFamilyName("sans-serif");
            using var font = new SKFont(face, 18); using var paint = new SKPaint { Color = SKColors.Teal };
            foreach (string label in new[] { "Start", "Finish" })
            {
                var c = pdf.BeginPage(300, 120);
                c.DrawText(label, 20, 50, SKTextAlign.Left, font, paint);
                pdf.EndPage();
            }
            pdf.Close();
        }
        var source = await PdfDocument.OpenAsync(bytes.ToArray(), tools);
        Assert.Equal(2, source.PageCount);
        Assert.Equal(2, await source.FindAsync("finish"));
        var page = await source.RenderAsync(2, 600);
        Assert.Equal((600, 240), (page.Width, page.Height));
        Assert.True(page.Pixels.ContainsAnyExcept((byte)255));
    }
}
