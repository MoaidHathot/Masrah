using Masrah.Playground;
using Masrah.Testing;

namespace Masrah.Tests;

public sealed class AcreTests
{
    private static StageTest Demo(params string[] args)
    {
        var options = Options.Parse(["acre", .. args]);
        return StageTest.Create(new Gallery(options.Film).Create(options)).WithSize(120, 40);
    }

    [Fact]
    public void TourPassesThroughBothArchwaysAndReturnsToItsOpeningFrame()
    {
        var app = Demo("--film");
        var opening = app.Canvas.Cells.ToArray();
        app.ExpectVisible("OLD PORT");
        app.Advance(7.Seconds());
        app.ExpectVisible("KHAN AL-UMDAN");
        app.Advance(6.Seconds());
        app.ExpectVisible("TEMPLARS' TUNNEL");
        app.Advance(5.Seconds());
        app.ExpectVisible("OLD PORT");
        Assert.NotEqual(opening, app.Canvas.Cells);
        app.Advance(2.Seconds());
        Assert.Equal(opening, app.Canvas.Cells);
    }

    [Fact]
    public void TourMatchesDirectSeeksAndOrderedShadingAtEveryTransition()
    {
        var live = Demo("--film");
        var elapsed = 0;
        foreach (var ms in new[] { 1700, 5730, 8123, 11250, 12200, 13777, 16400, 17100, 19500 })
        {
            live.Advance((ms - elapsed).Milliseconds());
            elapsed = ms;
            var direct = Demo("--film", "--serial");
            direct.Advance(ms.Milliseconds());
            // The status row indicates which shader was used.
            Assert.True(live.Canvas.Cells.AsSpan(0, 38 * 120).SequenceEqual(direct.Canvas.Cells.AsSpan(0, 38 * 120)),
                $"Different scene at {ms} ms");
        }
    }

    [Theory]
    [InlineData("port")]
    [InlineData("khan")]
    [InlineData("tunnel")]
    public void HoldFreezesMotionButKeepsLampsAndCameraResponsive(string view)
    {
        var app = Demo("--view", view, "--night");
        app.Advance(1.Seconds());
        app.Key(ConsoleKey.Spacebar, ' ');
        var lit = app.Canvas.Cells.ToArray();
        app.Advance(600.Milliseconds());
        Assert.Equal(0, app.Stats.BytesWritten);
        app.Key(ConsoleKey.L, 'l');
        Assert.False(lit.AsSpan(0, 38 * 120).SequenceEqual(app.Canvas.Cells.AsSpan(0, 38 * 120)));
        app.Key(ConsoleKey.L, 'l');
        Assert.Equal(lit, app.Canvas.Cells);
        app.Key(ConsoleKey.D2, '2');
        app.ExpectVisible("KHAN AL-UMDAN");
        app.WithSize(42, 14).Render();
        app.WithSize(120, 40).Render();
        app.ExpectVisible("KHAN AL-UMDAN");
    }

    [Fact]
    public void MouseLightFollowsThePointerAlongTheTunnelWall()
    {
        var ui = Demo("--view", "tunnel");
        // A single cell can already be saturated by a hanging lamp. Measure the
        // pool of light across the stonework, at a fixed time, instead.
        int WallLight()
        {
            var sum = 0;
            for (var y = 14; y <= 22; y++)
            for (var x = 22; x <= 32; x++)
                sum += ui.Canvas[x, y].Foreground.R + ui.Canvas[x, y].Background.R;
            return sum;
        }
        var before = WallLight();
        ui.Hover(27, 18);
        Assert.True(WallLight() > before + 1000);
        ui.Hover(90, 18);
        Assert.Equal(before, WallLight());
    }

    [Fact]
    public void PostcardSurvivesAnimatedWaterAndOnlyChangesOnSelection()
    {
        var ui = Demo("--view", "port");
        ui.NativeImages = true;
        ui.ClickAt(12, 11);
        ui.ExpectVisible("Akko Light");
        Assert.Single(ui.Canvas.Images);
        ui.Advance(450.Milliseconds());
        Assert.Equal(0, ui.Stats.ImagesSent);
        ui.Key(ConsoleKey.RightArrow);
        ui.ExpectVisible("Al-Jazzar Mosque");
        Assert.Equal(1, ui.Stats.ImagesSent);
        ui.Key(ConsoleKey.Escape);
        Assert.False(ui.Stage.QuitRequested);
        Assert.Empty(ui.Canvas.Images);
        ui.ExpectFocused("acre-view");
    }

    [Fact]
    public void PortPostcardsDistinguishBuildingsFromTheBoatBelow()
    {
        var ui = Demo("--view", "port", "--ascii");
        ui.NativeImages = true;
        ui.ClickAt(85, 10);
        ui.ExpectVisible("Al-Jazzar Mosque");
        Assert.Empty(ui.Canvas.Images);
        ui.Key(ConsoleKey.Escape);
        ui.ClickAt(85, 30);
        ui.ExpectVisible("Old Port");
        ui.Key(ConsoleKey.Escape);
        ui.ClickAt(52, 14);
        ui.ExpectVisible("Khan al-Umdan");
    }

    [Fact]
    public void SceneSpecificOptionsWorkInEitherOrderAndRejectIncompatibleViews()
    {
        var opts = Options.Parse(["--view", "khan", "acre", "--night"]);
        StageTest.Create(new Gallery().Create(opts)).ExpectVisible("KHAN AL-UMDAN");
        Assert.Throws<ArgumentException>(() => Options.Parse(["acre", "--view", "dive"]));
        Assert.Throws<ArgumentException>(() => Options.Parse(["soundings", "--view", "tunnel"]));
        Assert.Throws<ArgumentException>(() => Options.Parse(["acre", "--film", "--view", "port"]));
    }
}
