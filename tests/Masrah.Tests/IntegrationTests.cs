using System.Numerics;
using Masrah.Testing;

namespace Masrah.Tests;

public sealed class IntegrationTests
{
    [Fact]
    public void SpriteActorsAnimateInsideTheirClipsWithoutLeavingTrails()
    {
        var sprite = new Sprite(["###"], new Dictionary<char, Cell> { ['#'] = new('=', Rgb.Cyan, Rgb.Black) });
        var actor = new SpriteActor(sprite) { X = Animate.From(-2).To(4).Over(2.Seconds()) };
        var test = StageTest.Create(f => f.Actor(actor, new Rect(1, 0, 5, 1))).WithSize(7, 1);
        Assert.Equal(" =     \n", test.Text);
        test.Advance(1.Seconds());
        Assert.Equal("  ===  \n", test.Text);
        test.Advance(1.Seconds());
        Assert.Equal("     = \n", test.Text);
    }

    [Fact]
    public void ViewportClipsAndFollowsTheMouseWheel()
    {
        var scroll = new ScrollState { Focused = false };
        var test = StageTest.Create(f => f.Scroll(new(0, 1, 10, 3), scroll, 10, (canvas, area) =>
        {
            for (var i = 0; i < area.Height; i++) canvas.Text(area.X, area.Y + i, $"item {i}", Rgb.White);
        }));
        test.Render(new MouseInput(MouseKind.WheelDown, 0, 12, 2));
        Assert.Equal(0, scroll.Offset);
        test.Render(new MouseInput(MouseKind.WheelDown, 0, 3, 2));
        test.ExpectVisible("item 3");
        Assert.DoesNotContain("item 2", test.Text);
        test.Key(ConsoleKey.End);
        Assert.Equal(3, scroll.Offset);
        scroll.Focused = true;
        test.Key(ConsoleKey.End);
        test.ExpectVisible("item 9");
        Assert.Equal(7, scroll.Offset);
    }

    [Fact]
    public void FilmCanBeScrubbedWithoutMovingTheRuntimeClock()
    {
        var curve = new Keyframes(new(0, 1), new(2, 9, Easing.Linear), new(4, 0));
        double value = 0;
        var test = StageTest.Create(f => value = curve.At(f.Seconds));
        test.Advance(7.Seconds());
        Assert.Equal(0, value);
        test.Stage.Seek(1.Seconds());
        test.Render();
        Assert.Equal(5, value);
        Assert.Equal(5, curve.At(5, loop: true));
        Assert.Throws<ArgumentException>(() => new Keyframes(new(1, 10), new(1, 11)));
    }

    [Fact]
    public void NativeImageRequestsRequireAnAdvertisedFeatureAndFreshSize()
    {
        var reports = new TerminalReports();
        var display = new DisplayOptions();
        reports.Accept("?4;6c");
        reports.Accept("6;20;10t");
        Assert.False(reports.UseSixel(display, false));
        reports.Accept("?61;4;22c");
        Assert.True(reports.UseSixel(display, false));
        reports.ExpectSizeReply();
        Assert.False(reports.UseSixel(display, false));
        reports.Accept("6;999999999999;4t");
        Assert.False(reports.UseSixel(display, false));
        reports.Accept("6;24;12t");
        Assert.Equal(new CellPixels(12, 24), reports.ImagePixels(display));
        Assert.False(reports.UseSixel(display, true));
        Assert.False(reports.UseSixel(display with { Image = "blocks" }, false));
    }

    [Fact]
    public void ShaderAndTransformsRespectCoordinatesAndClearDepth()
    {
        var p = new PixelSurface(4, 3);
        p.Shader(px => Rgb.Lerp(Rgb.Black, Rgb.White, px.UV.X));
        Assert.True(p.Pixels[7].X > p.Pixels[0].X);
        p.Blit(new RgbImage(1, 1, [255, 0, 0]), Matrix3x2.CreateTranslation(1, 2));
        Assert.Equal(Vector3.UnitX, p.Row(2)[1]);
        p.Reflect(4, 0, 1, 0);
        Assert.True(p.Row(5)[1].X > p.Row(5)[1].Y);
        var before = p.Row(2)[2];
        p.Bloom(1, 0.6f);
        Assert.True(p.Row(2)[2].X > before.X);
    }

    [Fact]
    public void CapabilitiesDoNotForceAnInteractiveSessionOnPipesOrCi()
    {
        static string? Env(string key) => key switch { "TERM" => "xterm-256color", "WT_SESSION" => "app", _ => null };
        var display = new DisplayOptions();
        var live = TerminalCapabilities.Detect(display, false, false, true, Env);
        Assert.True(live.Interactive && live.Hyperlinks && live.SynchronizedUpdates);
        Assert.Equal(ColorMode.TrueColor, live.Colors);
        Assert.False(TerminalCapabilities.Detect(display, false, true, true, Env).Interactive);
        Assert.Equal(ColorMode.None, TerminalCapabilities.Detect(display, true, false, true, Env).Colors);
        Assert.False(TerminalCapabilities.Detect(display, false, false, false, name => name == "CI" ? "true" : Env(name)).Interactive);
        Assert.Equal(ColorMode.None, TerminalCapabilities.Detect(display with { Color = "truecolor" }, false, false, false,
            name => name == "NO_COLOR" ? "1" : Env(name)).Colors);
    }
}
