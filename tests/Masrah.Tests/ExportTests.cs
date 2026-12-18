using Masrah.Export;
using Masrah.Imaging.Stb;
using System.Xml.Linq;
using System.Text.Json;

namespace Masrah.Tests;

public class ExportTests
{
    [Fact]
    public void GifFramesSurviveMultipleDictionaryResetsAndPreserveTiming()
    {
        using var stream = new MemoryStream();
        var bytes = new byte[128 * 64 * 3];
        new Random(37).NextBytes(bytes);
        using (var gif = new GifWriter(stream, 128, 64))
        {
            gif.Write(new RgbImage(128, 64, bytes), 80.Milliseconds());
            gif.Write(new RgbImage(128, 64, new byte[bytes.Length]), 130.Milliseconds());
        }
        var decoded = StbImage.Gif(stream.ToArray()).ToArray();
        Assert.Equal(2, decoded.Length);
        Assert.Equal(80.Milliseconds(), decoded[0].Delay);
        Assert.Equal(130.Milliseconds(), decoded[1].Delay);
        Assert.Equal(Rgb.Black, decoded[1].Image.GetPixel(0, 0));
        for (var i = 0; i < bytes.Length; i++)
            Assert.InRange(Math.Abs(bytes[i] - decoded[0].Image.Pixels[i]), 0, i % 3 == 2 ? 63 : 31);
    }

    [Fact]
    public void TextExportsEscapeSourceAndSuppressDuplicateFrames()
    {
        var c = new Canvas(40, 5);
        c.Text(0, 0, "</script><img>&大", Rgb.Cyan);
        var svg = XDocument.Parse(c.Svg());
        Assert.Contains("</script><img>", svg.Root!.Value);
        using var html = new StringWriter();
        FrameExport.Html(html, [c]);
        Assert.DoesNotContain("</script><img>", html.ToString());
        using var cast = new StringWriter();
        FrameExport.Asciicast(cast, [(TimeSpan.Zero, c), (1.Seconds(), c), (2.Seconds(), new Canvas(20, 3))]);
        var lines = cast.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(4, lines.Length);
        Assert.Equal("r", JsonDocument.Parse(lines[2]).RootElement[1].GetString());
    }
}
