using Masrah.Examples;
using Masrah.Playground;
using Masrah.Testing;

namespace Masrah.Tests;

public sealed class PrismRelayTests
{
    private static StageTest Play(params string[] args)
    {
        var options = Options.Parse(["prism", .. args]);
        return StageTest.Create(new Gallery(options.Film).Create(options)).WithSize(120, 40);
    }

    [Fact]
    public void CrossingsPreserveColorsAndOnlyExactMatchesLock()
    {
        var first = new RelayBoard(1);
        Assert.Equal(1, first.Powered);
        Assert.False(first.Turn(0));
        Assert.True(first.Turn(42));
        Assert.True(first.Solved);
        // Red and blue cross at C4 and G4, but neither contaminates the other.
        Assert.Equal(4, first.Received(35));
        Assert.Equal(1, first.Received(44));
        Assert.Equal(42, first.Undo());
        Assert.False(first.Solved);
        Assert.Equal(0, first.Received(44));

        var mix = new RelayBoard(4);
        mix.Turn(12);
        mix.Turn(21);
        Assert.Equal(1, mix.Received(26));
        Assert.False(mix.Solved);
        mix.Turn(42);
        Assert.Equal(5, mix.Received(26)); // red + blue = magenta
        Assert.True(mix.Solved);
        mix.Reset();
        Assert.Equal(0, mix.Moves);
        Assert.Equal(-1, mix.Undo());
    }

    [Fact]
    public void FeedbackCanCirculateAndSplitWithoutDuplicatingPower()
    {
        var board = new RelayBoard(5);
        foreach (var i in new[] { 11, 15, 38, 42 }) Assert.True(board.Turn(i));
        Assert.True(board.Solved);
        Assert.Equal(5, board.Powered);
        Assert.Equal(4, board.Received(6));
        Assert.Equal(2, board.Received(35));
        board.Undo();
        Assert.False(board.Solved);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 3)]
    [InlineData(3, 3)]
    [InlineData(4, 3)]
    [InlineData(5, 3)]
    [InlineData(6, 4)]
    [InlineData(7, 5)]
    [InlineData(8, 6)]
    public void HintsReachParAndRecoverFromWrongTurns(int level, int par)
    {
        var board = new RelayBoard(level);
        Assert.False(board.Solved);
        Assert.Equal(par, board.Par);
        var rotors = board.Rotors.ToArray();
        for (var mask = 0; mask < (1 << rotors.Length); mask++)
        {
            board.Reset();
            for (var i = 0; i < rotors.Length && !board.Solved; i++)
                if ((mask & (1 << i)) != 0) board.Turn(rotors[i]);
            for (var i = 0; i < rotors.Length && !board.Solved; i++)
                Assert.True(board.Turn(board.Hint()));
            Assert.True(board.Solved);
            Assert.Equal(-1, board.Hint());
            if (mask == 0) Assert.Equal(par, board.Moves);
            foreach (var sink in board.Targets) Assert.Equal(board.Target(sink), board.Received(sink));
        }
    }

    [Fact]
    public void KeyboardAndPointerShareStateAcrossResizeUndoAndRestart()
    {
        var app = Play();
        app.ExpectVisible("FIRST LIGHT");
        var scene = Assert.IsType<PrismRelay>(app.Stage.CurrentScene);
        Assert.Equal(42, scene.Selected);
        app.Key(ConsoleKey.UpArrow);
        Assert.Equal(15, scene.Selected);
        app.Key(ConsoleKey.Spacebar, ' ');
        Assert.Equal(1, scene.Board.Moves);
        app.Type("uh");
        app.ExpectVisible("HINT  /  Turn G5");
        Assert.Equal(0, scene.Board.Moves);
        app.WithSize(80, 24).Click("relay", 42);
        app.ExpectVisible("CIRCUIT ONLINE");
        app.Advance(2.Seconds());
        app.Advance(1.Seconds());
        Assert.Equal(0, app.Stats.BytesWritten);
        app.Enter();
        Assert.Equal(2, scene.Board.Level);
        app.Tab(reverse: true);
        Assert.Equal(scene.Board.Rotors[^1], scene.Selected);
        app.Type(" r");
        Assert.Equal(0, scene.Board.Moves);
        Assert.Equal(scene.Board.Rotors[0], scene.Selected);
    }

    [Fact]
    public void AllRoomsCanBeClearedInOneSessionWithNoMotion()
    {
        var app = Play("--no-motion", "--ascii");
        app.Render();
        var scene = Assert.IsType<PrismRelay>(app.Stage.CurrentScene);
        for (var room = 1; room <= RelayBoard.LevelCount; room++)
        {
            Assert.Equal(room, scene.Board.Level);
            for (var step = 0; step < scene.Board.Par; step++) app.Type("h ");
            Assert.True(scene.Board.Solved);
            if (room != RelayBoard.LevelCount) app.Enter();
        }
        app.ExpectVisible("ALL RELAYS ONLINE");
        app.Enter();
        Assert.Equal(1, scene.Board.Level);
        Assert.False(scene.Board.Solved);
    }

    [Fact]
    public void RulesCoverTheBenchAndCanCloseWithoutMovingOrQuitting()
    {
        var app = Play();
        app.Type("i");
        app.ExpectVisible("HOW TO PLAY");
        var scene = Assert.IsType<PrismRelay>(app.Stage.CurrentScene);
        app.Type(" r8");
        Assert.Equal(1, scene.Board.Level);
        Assert.Equal(0, scene.Board.Moves);
        app.Key(ConsoleKey.Escape);
        Assert.False(app.Stage.QuitRequested);
        app.Type("i");
        app.ClickAt(22, 11);
        app.ExpectVisible("FIRST LIGHT");
        Assert.Equal(0, scene.Board.Moves);
    }

    [Fact]
    public void HoldStopsTheOpticsClockAndThePlayerCanStillMove()
    {
        var app = Play("--level", "8");
        app.Advance(1.Seconds());
        app.Type("p");
        app.Advance(1.Seconds());
        Assert.Equal(0, app.Stats.BytesWritten);
        app.Click("relay", 3);
        Assert.True(app.Stats.ChangedCells > 0);
        app.Type("p");
        app.Advance(100.Milliseconds());
        Assert.InRange(app.Stats.ChangedCells, 1, app.Stats.TotalCells - 1);
    }

    [Fact]
    public void FilmIsSeekableAndOnlyFilmPlaysAutomatically()
    {
        var a = Play("--film");
        var b = Play("--film");
        a.Advance(2.Seconds());
        a.Advance(5.Seconds());
        a.Advance(8200.Milliseconds());
        b.Advance(15200.Milliseconds());
        Assert.Equal(a.Canvas.Cells, b.Canvas.Cells);
        b.Advance(3.Seconds());
        b.ExpectVisible("CIRCUIT ONLINE");
        var live = Play();
        live.Advance(18200.Milliseconds());
        live.ExpectVisible("FIRST LIGHT");
        Assert.DoesNotContain("CIRCUIT ONLINE", live.Text);
        Assert.Throws<ArgumentException>(() => Options.Parse(["prism", "--level", "0"]));
        Assert.Throws<ArgumentException>(() => Options.Parse(["acre", "--level", "1"]));
    }
}
