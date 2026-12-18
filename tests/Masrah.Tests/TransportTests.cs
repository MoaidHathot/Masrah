using Masrah.Imaging.Stb;

namespace Masrah.Tests;

public class TransportTests
{
    [Fact]
    public void InlineReplacesOnlyItsOwnRowsAndSuppressesUnchangedOutput()
    {
        var writer = new InlineWriter();
        var canvas = new Canvas(40, 4);
        canvas.Text(1, 2, "working", Rgb.White);
        Assert.Contains("working", writer.Render(canvas));
        Assert.Empty(writer.Render(canvas));
        var smaller = writer.Render(new Canvas(20, 2), "ok\x1b[2J");
        Assert.Contains("\x1b[3A", smaller);
        Assert.DoesNotContain("\x1b[2J", smaller, StringComparison.Ordinal);
        Assert.DoesNotContain("1049", smaller);
        Assert.EndsWith("\r\n", writer.Finish());
    }
    [Fact]
    public void NoColorAllowsCursorMovementButPlainAndPipedOutputStayEscapeFree()
    {
        static string? Env(string key) => key == "NO_COLOR" ? "1" : null;
        var caps = TerminalCapabilities.Detect(new(), false, false, true, Env);
        Assert.True(caps.Interactive);
        Assert.Equal(ColorMode.None, caps.Colors);
        Assert.False(TerminalCapabilities.Detect(new(Plain: true), false, false, true, Env).Interactive);
        var c = new Canvas(32, 6);
        c.Text(1, 1, "Hello", Rgb.Cyan);
        var writer = new AnsiWriter(caps.Colors);
        var text = writer.Render(c);
        Assert.Contains("\x1b[", text);
        Assert.DoesNotContain("38;", text);
        Assert.DoesNotContain("48;", text);
        Assert.DoesNotContain('\x1b', writer.Snapshot(c));
    }

    [Theory]
    [InlineData(ImageProtocol.Kitty)]
    [InlineData(ImageProtocol.ITerm2)]
    public void NativeImageTransportsRespectPacketBoundariesStabilityAndReplacement(ImageProtocol protocol)
    {
        var c = new Canvas(32, 6) { NativeImages = true };
        var data = new byte[80 * 40 * 3];
        new Random(42).NextBytes(data);
        var image = new RgbImage(80, 40, data);
        var writer = new AnsiWriter { Protocol = protocol };
        c.Image(new(0, 0, 8, 2), image);
        var result = writer.Render(c);
        Assert.Equal(1, writer.Stats.ImagesSent);
        Assert.Empty(writer.Render(c));
        if (protocol == ImageProtocol.Kitty)
        {
            var packets = result.Split("\x1b_G").Skip(1).Select(x => x.Split(';', 2)[1].Split("\x1b\\")[0]).ToArray();
            Assert.Equal(4, packets.Length);
            Assert.All(packets, payload => Assert.InRange(payload.Length, 1, 4096));
            Assert.Equal(data, Convert.FromBase64String(string.Concat(packets)));
            c.Clear(default);
            Assert.Contains("a=d,d=I", writer.Render(c));
        }
        else
        {
            var png = Convert.FromBase64String(result.Split("height=2:")[1].Split('\a')[0]);
            Assert.Equal(data, StbImage.TryDecode(png)!.Pixels.ToArray());
        }
    }
}
