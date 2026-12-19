using Masrah.Playground;
using Masrah.Testing;

namespace Masrah.Tests;

public class SoundingsTests
{
    private static StageTest Demo(params string[] args)
    {
        var options = Options.Parse(args);
        return StageTest.Create(new Gallery(options.Film).Create(options)).WithSize(160, 47);
    }

    [Fact]
    public void DefaultHasGalleryNavigationAndOwnCommands()
    {
        var ui = Demo();
        ui.ExpectVisible("PUGET SOUND");
        ui.Key(ConsoleKey.F2);
        ui.ExpectVisible("Soundings.cs");
        ui.Key(ConsoleKey.Escape);
        ui.Key(ConsoleKey.C, 'c');
        ui.ExpectVisible("Commands");
        ui.Type("rain");
        ui.Enter();
        ui.ExpectVisible("RAIN");
        ui.Key(ConsoleKey.Oem6, ']');
        ui.Advance(1.Seconds());
        ui.ExpectVisible("ELLIOTT BAY");
    }

    [Fact]
    public void WindAndAuroraMoveAboveTheSoundAndFreezeOnHold()
    {
        var ui = Demo("soundings", "--view", "waterline", "--night");
        // Open sky to the left of the Needle: no plane or birds in this interval.
        Cell[] Sky() => Enumerable.Range(0, 6).SelectMany(y => ui.Canvas.Row(y)[..18].ToArray()).ToArray();
        var opening = Sky();
        ui.Advance(2.Seconds());
        Assert.NotEqual(opening, Sky());
        var dry = ui.Canvas.Cells.ToArray();
        ui.Key(ConsoleKey.R, 'r');
        var wet = ui.Canvas.Cells.ToArray();
        Assert.NotEqual(dry[..(20 * 160)], wet[..(20 * 160)]);
        Assert.Equal(dry[(26 * 160)..(45 * 160)], wet[(26 * 160)..(45 * 160)]);
        ui.Key(ConsoleKey.R, 'r');
        Assert.Equal(dry, ui.Canvas.Cells);
        ui.Key(ConsoleKey.R, 'r');
        ui.Key(ConsoleKey.Spacebar, ' ');
        ui.Advance(1.Seconds());
        Assert.Equal(0, ui.Stats.BytesWritten);
    }

    [Theory]
    [InlineData("waterline")]
    [InlineData("dive")]
    public void LeftFacingPodAdvancesDuringTheFormerBackwardsLeg(string view)
    {
        var ui = Demo("--view", view);
        // Follow the leading edge of the adult's dark silhouette away from the kelp.
        int Nose()
        {
            for (var x = 24; x < 125; x++)
            for (var y = view == "dive" ? 14 : 26; y < 39; y++)
            {
                var pixel = ui.Canvas[x, y];
                if (IsInk(pixel.Background) || IsInk(pixel.Foreground)) return x;
            }
            throw new InvalidOperationException("Missing adult orca");
        }
        static bool IsInk(Rgb color) => color is { R: < 7, G: < 20, B: >= 30 and <= 42 };
        ui.Advance(11500.Milliseconds());
        var start = Nose();
        ui.Advance(3.Seconds());
        Assert.True(Nose() < start - 5);
    }

    [Fact]
    public void GullsTravelWestAndOnlyRestartOnceOffscreen()
    {
        var ui = Demo("--view", "flight").WithSize(320, 92);
        // Track the rendered flock, not the phase of any individual wing. The sky
        // is 320 logical units wide and the gulls use a distinct blue-black ink.
        static bool Gull(Rgb c) => c is { R: 24, G: 52, B: 82 };
        int[] Columns() => Enumerable.Range(0, 320).Where(x => Enumerable.Range(10, 21).Any(y =>
        {
            var cell = ui.Canvas[x, y];
            return Gull(cell.Background) || Gull(cell.Foreground);
        })).ToArray();

        var previous = Columns().Average();
        for (var second = 1; second <= 15; second++)
        {
            ui.Advance(1.Seconds());
            var center = Columns().Average();
            Assert.True(center < previous, $"Reversed at {second}s: {previous} -> {center}");
            previous = center;
        }
        Assert.True(previous < 60);
        ui.Advance(4.Seconds());
        Assert.Empty(Columns());
        ui.Advance(3.Seconds());
        Assert.True(Columns().Average() > 280);
    }

    [Fact]
    public void FerryAndFloatplaneHaveIndependentTracksAndStableNativeIllustrations()
    {
        var ui = Demo("--view", "flight");
        ui.NativeImages = true;
        ui.Advance(2.Seconds());
        ui.ClickAt(120, 7);
        ui.ExpectVisible("Floatplane");
        Assert.Single(ui.Canvas.Images);
        ui.Advance(100.Milliseconds());
        Assert.Equal(0, ui.Stats.ImagesSent);
        ui.Key(ConsoleKey.Escape);
        ui.ClickAt(63, 26);
        ui.ExpectVisible("Washington State Ferry");
        Assert.False(ui.Stage.QuitRequested);
    }

    [Fact]
    public void DistantFlightIsClickableUntilItPassesBehindTheNeedle()
    {
        var ui = Demo("--view", "flight");
        ui.Advance(6667.Milliseconds());
        ui.ClickAt(119, 9);
        ui.ExpectVisible("Blue floatplane");
        ui.Key(ConsoleKey.Escape);
        ui.Advance(10413.Milliseconds());
        ui.ClickAt(30, 10);
        ui.ExpectVisible("Space Needle");
    }

    [Fact]
    public void BreachesMoveAcrossTheBayAndScaleWithDistance()
    {
        static int At(int milliseconds, int x, int y)
        {
            var ui = Demo("--view", "flight", "--night");
            ui.Advance(milliseconds.Milliseconds());
            // Measure the visible dark body in the water, excluding the skyline.
            var size = ui.Canvas.Cells.Skip(27 * 160).Take(18 * 160)
                .Count(c => c.Background is { R: < 7, G: < 20, B: >= 30 and <= 42 });
            ui.ClickAt(x, y);
            ui.ExpectVisible("Orca");
            return size;
        }

        var right = At(0, 111, 32);
        var left = At(6667, 46, 31);
        var distant = At(13333, 81, 29);
        var near = At(20000, 74, 34);
        Assert.True(right > left && left > distant);
        Assert.True(near > 3 * distant);
    }

    [Fact]
    public void ElevatorReflectionMovesAwayFromShoreAsTheLiftRises()
    {
        var ui = Demo("--view", "flight", "--night");
        int RedLight(int y)
        {
            var sum = 0;
            for (var row = y; row < y + 3; row++)
            for (var x = 28; x <= 32; x++)
                sum += ui.Canvas[x, row].Foreground.R + ui.Canvas[x, row].Background.R;
            return sum;
        }
        var shore = RedLight(27);
        var bay = RedLight(35);
        ui.Advance(5.Seconds());
        Assert.True(RedLight(27) < shore - 200);
        Assert.True(RedLight(35) > bay + 200);
    }

    [Fact]
    public void AuroraCastsMovingLightAcrossOpenWater()
    {
        var ui = Demo("--view", "flight", "--night");
        // This patch faces the open sky west of the Needle. No boat, whale or
        // lighthouse crosses it during this interval.
        int GreenLight()
        {
            var sum = 0;
            for (var y = 38; y <= 44; y++)
            for (var x = 0; x <= 22; x++)
                sum += ui.Canvas[x, y].Foreground.G + ui.Canvas[x, y].Background.G;
            return sum;
        }
        ui.Advance(2.Seconds());
        var bright = GreenLight();
        ui.Advance(3.Seconds());
        Assert.True(GreenLight() < bright - 500);
        ui.Key(ConsoleKey.Spacebar, ' ');
        ui.Advance(1.Seconds());
        Assert.Equal(0, ui.Stats.BytesWritten);
    }

    [Fact]
    public void NightWheelTurnsAndCityLightsMoveWhenNoTrafficCrossesThem()
    {
        var ui = Demo("--view", "flight", "--night").WithSize(240, 77);
        Cell[] Crop(int x, int y, int w, int h) => Enumerable.Range(y, h)
            .SelectMany(row => ui.Canvas.Row(row).Slice(x, w).ToArray()).ToArray();
        var rim = Crop(104, 33, 16, 5);
        var tower = Crop(71, 24, 8, 14);
        var beacon = Crop(43, 10, 6, 4);
        ui.Advance(750.Milliseconds());
        Assert.NotEqual(rim, Crop(104, 33, 16, 5));
        Assert.NotEqual(tower, Crop(71, 24, 8, 14));
        Assert.NotEqual(beacon, Crop(43, 10, 6, 4));
        ui.Key(ConsoleKey.Spacebar, ' ');
        ui.Advance(800.Milliseconds());
        Assert.Equal(0, ui.Stats.BytesWritten);
    }

    [Fact]
    public void LighthouseBeamSweepsBetweenTheRidgeAndTheShore()
    {
        var ui = Demo("--view", "flight", "--night");
        // Two small areas on the mountain, clear of the moving ferry and plane.
        int Light(int y)
        {
            var sum = 0;
            for (var x = 104; x < 110; x++)
                sum += ui.Canvas[x, y].Foreground.R + ui.Canvas[x, y].Background.R;
            return sum;
        }
        ui.Advance(1667.Milliseconds());
        var ridge = Light(18);
        var shore = Light(22);
        ui.Advance(3333.Milliseconds());
        Assert.True(Light(18) > ridge + 100);
        Assert.True(Light(22) < shore - 100);
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(5.1666666667)]
    public void BreachBoundariesDoNotWipeTheMovingForeground(double boundary)
    {
        var ui = Demo("--view", "flight", "--night").WithSize(240, 77);
        ui.Advance(TimeSpan.FromSeconds(boundary - .0001));
        var before = ui.Canvas.Cells.ToArray();
        ui.Advance(TimeSpan.FromSeconds(.0002));
        var changed = 0;
        for (var i = 65 * 240; i < 75 * 240; i++)
            if (ui.Canvas.Cells[i] != before[i]) changed++;
        // Allow a few quantization boundaries; the old full-width reset changed ~90 cells.
        Assert.InRange(changed, 0, 24);
    }

    [Fact]
    public void LandingThrowsSprayThatSettlesBeforeTheNextBreach()
    {
        var ui = Demo("--view", "flight");
        int Spray()
        {
            var count = 0;
            for (var y = 27; y < 38; y++)
            for (var x = 70; x < 138; x++)
            {
                var cell = ui.Canvas[x, y];
                if (Foam(cell.Foreground) || Foam(cell.Background)) count++;
            }
            return count;
        }
        static bool Foam(Rgb c) => c is { R: > 210, G: > 215, B: > 175 };
        ui.Advance(1200.Milliseconds());
        var peak = Spray();
        ui.Advance(2.Seconds());
        Assert.True(peak > Spray() + 4);
    }

    [Fact]
    public void TourIsSeekableAndParallelAndOrderedArtworkMatch()
    {
        var fast = Demo("--film");
        var ordered = Demo("--film", "--serial");
        foreach (var delta in new[] { 0, 3800, 2900, 1700, 4100, 4200, 2900 })
        {
            fast.Advance(delta.Milliseconds());
            ordered.Advance(delta.Milliseconds());
            Assert.True(fast.Canvas.Cells.AsSpan(0, 45 * 160).SequenceEqual(ordered.Canvas.Cells.AsSpan(0, 45 * 160)));
        }
        var direct = Demo("--film");
        direct.Advance(19600.Milliseconds());
        Assert.Equal(fast.Canvas.Cells, direct.Canvas.Cells);
    }
}
