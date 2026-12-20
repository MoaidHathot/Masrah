using Masrah.Globalization;
using Masrah.Testing;

namespace Masrah.Tests;

public class ConsumerParityTests
{
    [Fact]
    public void DrawingFallbackPreservesSanitizedTextAndWideCellsAcrossLayers()
    {
        const string text = "café e\u0301 180°C שלום مرحبا 界🎬";
        var options = new DisplayOptions(Ascii: true) { AsciiDecorationsOnly = true };
        var stage = Stage.Create().WithDisplay(options).Draw(f =>
        {
            f.Canvas.Box(f.Bounds, Rgb.White);
            f.Layer("content", c => c.Text(1, 1, text + "\x1b\u202e", Rgb.Cyan), cached: true);
            f.Canvas.Set(1, 2, '▶', Rgb.White);
            f.Canvas.Text(3, 2, "🎬", Rgb.White, maxWidth: 1);
        });
        var canvas = stage.RenderAt(42, 4, TimeSpan.Zero, nativeImages: true);
        Assert.False(canvas.NativeImages);
        Assert.Equal('+', canvas[0,0].Glyph);
        Assert.Equal('>', canvas[1,2].Glyph);
        Assert.Equal(' ', canvas[3,2].Glyph);
        Assert.Contains(text, canvas.ToPlainText());
        Assert.DoesNotContain('\x1b', canvas.ToPlainText());
        Assert.DoesNotContain('\u202e', canvas.ToPlainText());
        Assert.Equal(2, canvas.Cells.Count(c => c.IsContinuation));
        Assert.Equal("界….", DisplayText.Truncate("界…café", 4, asciiEllipsis: true));
        Assert.Equal("界…", DisplayText.Truncate("界…", 3, asciiEllipsis: true));
        new CanvasCapture(canvas).Validate();
        stage.WithDisplay(options with { AsciiDecorationsOnly = false });
        var strict = stage.RenderAt(42, 4, TimeSpan.FromSeconds(1));
        Assert.All(strict.ToPlainText(), ch => Assert.True(ch < 128));
        Assert.Contains("180?C", strict.ToPlainText());
    }

    [Fact]
    public void DecoratedAsciiFieldScrollsAndHitsWithTheSameWidthsAsItsText()
    {
        var field = new TextField();
        field.Set("abc界🎬z");
        field.MoveTo(3);
        var stage = Stage.Create().WithDisplay(new DisplayOptions(Ascii: true) { AsciiDecorationsOnly = true })
            .Draw(f => f.Field("entry", f.Bounds, field, "Name"));
        var c = stage.RenderAt(8, 4, TimeSpan.Zero); // 4 cells inside the box
        Assert.Equal('界', c[4, 2].Glyph);
        Assert.True(c[5, 2].IsContinuation);
        Assert.Equal(c[4, 2].Background, c[5, 2].Background);
        stage.RenderAt(8, 4, TimeSpan.FromMilliseconds(1), [new MouseInput(MouseKind.Press, 0, 5, 2)]);
        Assert.Equal(3, field.Cursor);
        stage.RenderAt(8, 4, TimeSpan.FromMilliseconds(2), [new KeyInput(ConsoleKey.RightArrow, Modifiers: ConsoleModifiers.Shift)]);
        Assert.Equal(1, field.SelectionLength); // standard Masrah fields still support selection
        field.Insert("é", 1);
        Assert.Equal("abcé🎬z", field.Text);
    }

    [Fact]
    public void AColumnBudgetNeverCutsACombiningSequenceOrAnEmojiInHalf()
    {
        const string name = "cafe\u0301🎬界";
        Assert.Equal("cafe\u0301", DisplayText.Prefix(name, 5));
        Assert.Equal("cafe\u0301🎬", DisplayText.Prefix(name, 6));
        Assert.Same(name, DisplayText.Prefix(name, 8));
        Assert.Empty(DisplayText.Prefix("界", 1));
        Assert.Empty(DisplayText.Prefix(name, 0));
    }

    [Theory]
    [InlineData(Direction.Auto)]
    [InlineData(Direction.Logical)]
    public void FieldProjectionKeepsCaretAndItsWholeClusterVisible(Direction direction)
    {
        foreach (var logical in new[] { "ב" + new string('ג',120) + "ד", "مرحبا 12:34 لا", "שָׁלוֹם https://example.org/ab?x=12 🎬אבג" })
        {
            var line = Bidi.Layout(logical, direction);
            foreach (int width in new[] { 5, 17, 40 })
            foreach (int index in line.Clusters.Select(g => g.LogicalIndex).Append(logical.Length))
            {
                var view = line.Window(width, index, true);
                var c = new Canvas(width, 1) { Ascii = true, AsciiDecorationsOnly = true, TextTransform = Bidi.ForTerminal };
                view.Draw(c, 0, 0, Rgb.White);
                Assert.InRange(view.CaretColumn, 0, width - view.CaretWidth);
                if (index < logical.Length)
                {
                    Assert.Equal(index, view.HitTest(view.CaretColumn));
                    Assert.Equal(index, view.HitTest(view.CaretColumn + view.CaretWidth - 1));
                }
                if (logical.Length > 100 && index == 0) Assert.Contains('ב', c.ToPlainText());
                if (logical.Length > 100 && index == logical.Length)
                {
                    Assert.Contains('ד', c.ToPlainText());
                    Assert.Equal(logical.Length, view.HitTest(view.CaretColumn));
                }
                new CanvasCapture(c).Validate();
            }
        }
    }

    [Fact]
    public void MixedLineEndNeverHighlightsJustTheSecondHalfOfAnAdjacentWideCluster()
    {
        var line = Bidi.Layout("A🎬אב");
        var view = line.Window(5, line.Length, false);
        var c = new Canvas(5, 1);
        view.Draw(c, 0, 0, Rgb.Cyan);
        Assert.False(c[view.CaretColumn, 0].IsContinuation);
        Assert.Equal(c[view.CaretColumn, 0].Cluster == "🎬" ? 2 : 1, view.CaretWidth);
        Assert.Equal(-1, Bidi.Layout("A界").Window(2, 0, false).HitTest(1));
        var leftAligned = Bidi.Layout("אב");
        var end = leftAligned.Window(6, leftAligned.Length, false);
        Assert.Equal(leftAligned.Length, end.HitTest(end.CaretColumn));
    }

    [Fact]
    public void RestrictedAutoNeverEscalatesAnEnvironmentHintOrKittyReply()
    {
        var reports = new TerminalReports();
        var options = new DisplayOptions { AutomaticImages = ImageProtocols.Sixel };
        var caps = new TerminalCapabilities(ColorMode.TrueColor, true, false, false, false);
        string? Env(string name) => name switch { "TERM_PROGRAM" => "iTerm.app", "TERM" => "xterm-kitty", "KITTY_WINDOW_ID" => "1", _ => null };
        ImageProtocol? Active(DisplayOptions o) => NativeImageProtocol.Resolve(o, caps, reports, Env);
        Assert.Equal(ImageProtocol.Kitty, Active(new()));
        Assert.Null(Active(options));
        Assert.Equal(ImageProtocol.Sixel, Active(options with { Image = "sixel" }));
        Assert.Null(Active(options with { Ascii = true, Image = "sixel" }));
        reports.Accept("?62;4c");
        Assert.Null(Active(options));
        reports.Accept("6;21;9t");
        Assert.Equal(ImageProtocol.Sixel, Active(options));
        Assert.Null(Active(options with { Image = "blocks" }));
        Assert.Null(Active(options with { AutomaticImages = ImageProtocols.None }));
        Assert.Null(NativeImageProtocol.Resolve(options, caps with { Interactive = false }, reports, Env));
        Assert.Null(NativeImageProtocol.Resolve(options, caps with { Colors = ColorMode.None }, reports, Env));
        reports.ExpectSizeReply();
        Assert.Null(Active(options));
        Assert.Equal(ImageProtocol.Sixel, Active(options with { CellSize = new(20,40) }));
        Assert.Null(NativeImageProtocol.Resolve(new(), caps, reports, key => key == "TMUX" ? "1" : Env(key)));
        Assert.Equal(ImageProtocol.ITerm2, NativeImageProtocol.Resolve(new(), caps, reports, key => key == "TERM_PROGRAM" ? "iTerm.app" : null));
        Assert.Null(NativeImageProtocol.Resolve(options, caps, reports, key => key == "TERM_PROGRAM" ? "iTerm.app" : null));
        var input = new TerminalInput(reports) { ExtendedReports = true };
        foreach (var ch in "\x1b_Gi=71938;OK\x1b\\") input.Feed(new ConsoleKeyInfo(ch, ConsoleKey.None, false, false, false), .1);
        Assert.True(reports.KittyGraphics);
        Assert.Null(Active(options));
        reports.Accept("6;40;20t");
        Assert.Equal(ImageProtocol.Sixel, Active(options));
        Assert.Equal(ImageProtocol.Kitty, Active(new()));
        Assert.Equal(ImageProtocol.Sixel, NativeImageProtocol.Resolve(new(), caps, reports, key => key == "TMUX" ? "1" : Env(key)));
    }
}
