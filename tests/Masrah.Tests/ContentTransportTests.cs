namespace Masrah.Tests;

public class ContentTransportTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void ScrollRequiresAnExactOverlapAndNeverMovesTheStatusBar(int delta)
    {
        var canvas = new Canvas(48, 10);
        var writer = new AnsiWriter { AllowScrollRegions = true };
        void Draw(int offset)
        {
            canvas.Clear(default);
            for (int i = 1; i < 9; i++) canvas.Row(i).Fill(new((char)('C' + i + offset), Rgb.White, Rgb.Black));
            canvas.Text(0, 9, "Status", Rgb.White);
            canvas.HintScroll(new(0, 1, 48, 8), delta);
        }
        Draw(0); writer.Render(canvas);
        Draw(delta);
        var update = writer.Render(canvas);
        Assert.Contains($"\e[2;9r\e[{Math.Abs(delta)}{(delta > 0 ? 'S' : 'T')}\e[r", update);
        Assert.Equal(48 * Math.Abs(delta), writer.Stats.ChangedCells);
        Assert.Empty(writer.Render(canvas));
        Draw(delta * 2); canvas.Set(27, 4, '!', Rgb.Cyan);
        Assert.DoesNotContain("\e[2;9r", writer.Render(canvas));
        Draw(0); writer.Render(canvas); Draw(delta);
        canvas.Images.Add(new(0, 1, 1, 1, new RgbImage(1, 1, [0, 1, 2])));
        Assert.DoesNotContain("\e[2;9r", writer.Render(canvas));
    }

    [Fact]
    public void LargeReorderedSetKeepsStableImagesAndRetiresOnlyMissingOnes()
    {
        var canvas = new Canvas(100, 12);
        var writer = new AnsiWriter { Protocol = ImageProtocol.Kitty, ImagePixels = new(1, 1) };
        var image = new RgbImage(1, 1, [0, 1, 2]);
        for (int x = 0; x < 100; x++) canvas.Images.Add(new(x, 0, 1, 1, image));
        writer.Render(canvas);
        canvas.Images.Reverse();
        Assert.Empty(writer.Render(canvas));
        canvas.Images[3] = canvas.Images[3] with { Y = 2 };
        Assert.Contains("a=p", writer.Render(canvas));
        Assert.Equal(99, writer.Transport.Reused);
        Assert.Equal(1, writer.Transport.Moved);
        canvas.Images.RemoveAt(3);
        Assert.Contains("a=d", writer.Render(canvas));
        Assert.Equal(99, writer.Transport.Reused);
    }

    [Fact]
    public void RegionCacheSurvivesTranslationAndRepaintsOnlyInvalidatedRows()
    {
        int x = 1, version = 0, calls = 0;
        Frame? frame = null;
        var stage = Stage.Create().Draw(f =>
        {
            frame = f;
            f.Region("content", new(x, 0, 20, 8), version, (c, dirty) =>
            {
                calls++;
                for (int y = dirty.Y; y < dirty.Bottom; y++) c.Text(1, y, $"界{calls}", Rgb.White);
            });
        });
        stage.Diagnostics.Profiling = true;
        var canvas = stage.RenderAt(60, 12, TimeSpan.Zero);
        x = 4; stage.RenderAt(60, 12, TimeSpan.Zero);
        Assert.Equal(1, calls); Assert.Equal(RedrawCause.Reused, stage.Diagnostics.Regions.Single().Cause);
        frame!.InvalidateRegion("content", new(2, 5, 1, 1));
        stage.RenderAt(60, 12, TimeSpan.Zero);
        Assert.Equal('2', canvas[7, 5].Glyph); Assert.Equal('1', canvas[7, 6].Glyph);
        Assert.Equal(20, stage.Diagnostics.Regions.Single().PaintedCells);
        version++; stage.RenderAt(60, 12, TimeSpan.Zero);
        Assert.Equal('3', canvas[7, 6].Glyph);
    }

    [Fact]
    public void PrecisionScrollingKeepsTheFractionAndStopsAnimatingAtTheGoal()
    {
        var scroll = new ScrollState { Smooth = true, WheelLines = 2 };
        var stage = Stage.Create().Draw(f => f.Scroll(f.Bounds, scroll, 100, (_, _) => { }));
        var wheel = new MouseInput(MouseKind.WheelDown, 0, 5, 3) { Steps = .25 };
        stage.RenderAt(36, 10, TimeSpan.Zero, [wheel]);
        Assert.Equal(0, scroll.Offset);
        stage.RenderAt(36, 10, TimeSpan.FromMilliseconds(10), [wheel, wheel, wheel]);
        Assert.True(stage.Animating);
        for (int i = 2; i <= 12; i++) stage.RenderAt(36, 10, TimeSpan.FromMilliseconds(i * 16));
        Assert.Equal(2, scroll.Offset); Assert.False(stage.Animating);
        scroll.ResolveAnchor = () => 32; scroll.Reflow = ScrollReflow.Anchor; scroll.Resize(120, 12);
        Assert.Equal(32, scroll.Offset);
    }

    [Fact]
    public void ConflictsAreScopedAndAlternatesAreExecutable()
    {
        int calls = 0;
        var paste = new Command("Paste", () => calls++).Shortcut("Ctrl+V").Alternate("F6");
        var commands = new CommandMap(paste, new Command("Other", () => { }).Shortcut("F6 G"),
            new Command("Scoped", () => { }).InGroup("page").Shortcut("F6"));
        Assert.Single(commands.Conflicts());
        Assert.Equal("F6", paste.Hint(s => s != "Ctrl+V"));
        var stage = Stage.Create().Draw(f => { f.UseCommands(commands); f.CommandBar(f.Bounds.Row(0), commands); });
        stage.RenderAt(40, 4, TimeSpan.Zero);
        stage.RenderAt(40, 4, TimeSpan.Zero, [new KeyInput(ConsoleKey.F6)]);
        Assert.Equal(1, calls);
    }
}
