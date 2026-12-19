using Masrah.Testing;

namespace Masrah.Tests;

public class EnhancedKeyboardTests
{
    private static void Send(TerminalInput input, string text)
    {
        foreach (var ch in text) input.Feed(new ConsoleKeyInfo(ch, ConsoleKey.None, false, false, false), .1);
    }
    [Fact]
    public void SplitDeviceRepliesAreBoundedAndNeverActivateShortcuts()
    {
        var reports = new TerminalReports();
        var parser = new TerminalInput(reports) { ExtendedReports = true };
        Assert.Empty(reports.EnableKeyboard());
        Send(parser, "\x1bP>|kitty(0.48.2)\x1b");
        Assert.Null(reports.TerminalName);
        Send(parser, "\\\x1b_Gi=71938;OK\x1b\\\x1b[?0u\x1b[?2026;2$y");
        Assert.Equal("kitty", reports.TerminalName);
        Assert.Equal("0.48.2", reports.TerminalVersion);
        Assert.True(reports.KittyGraphics);
        Assert.Equal(CapabilitySource.Reported, reports.ImageSource(new(), ImageProtocol.Kitty));
        Assert.Equal(CapabilitySource.Configured, reports.ImageSource(new(Image: "blocks"), null));
        Assert.Equal(CapabilitySource.Inferred, reports.ImageSource(new(), ImageProtocol.ITerm2));
        Assert.Equal(2, reports.Mode(2026));
        Assert.Equal(TerminalReports.PushKeyboard, reports.EnableKeyboard());
        Assert.Empty(reports.EnableKeyboard());
        Assert.Equal(TerminalReports.PopKeyboard, reports.RestoreKeyboard());
        Assert.Empty(reports.RestoreKeyboard());
        Send(parser, "\x1bP>|" + new string('x', 700) + "\x1b\\\x1b[9999999u\x1b[120;1:8u");
        Assert.False(parser.TryRead(out _));
        Assert.Equal("kitty", reports.TerminalName);
    }

    [Fact]
    public void PressRepeatReleaseAndUnicodeAreNotDuplicateCommands()
    {
        var parser = new TerminalInput(new TerminalReports());
        Send(parser, "\x1b[97:65;2:1;65u\x1b[97;1:2u\x1b[97;1:3u\x1b[128025u\x1b[1;5:3A");
        var app = StageTest.Create(f => f.Widget(editor, f.Bounds));
        var seen = 0;
        while (parser.TryRead(out var e))
        {
            app.Render(e);
            if (seen++ == 0) Assert.True(app.Stage.Input.IsDown(ConsoleKey.A));
        }
        Assert.Equal(5, seen);
        Assert.False(app.Stage.Input.IsDown(ConsoleKey.A));
        Assert.True(app.Stage.Input.Released(ConsoleKey.UpArrow));
        Assert.Equal("Aa🐙", editor.Value);
        Send(parser, "\x1b[27;1:3u");
        Assert.True(parser.TryRead(out var release));
        app.Render(release);
        Assert.False(app.Stage.QuitRequested);
    }
    private readonly TextInput editor = TextInput.Create("text");

    [Fact]
    public void AltPrefixesSurviveProbesAndSuperIsNotAnOrdinaryShortcut()
    {
        var input = new TerminalInput(new TerminalReports()) { ExtendedReports = true };
        Send(input, "\x1bP"); input.Expire(.18);
        Assert.True(input.TryRead(out var prefix));
        Assert.Equal(new KeyInput(ConsoleKey.P, 'P', ConsoleModifiers.Alt), prefix);
        Send(input, "\x1b[97;9u");
        Assert.True(input.TryRead(out var extended));
        var fired = false;
        var map = new CommandMap(Command.Create("a", "Action", () => fired = true).Shortcut("A"));
        var app = StageTest.Create(f => f.UseCommands(map));
        app.Render(extended);
        Assert.False(fired);
        Assert.Equal(KeyFlags.Super, app.Stage.Input.KeyEvents.Single().Flags);
    }
}
