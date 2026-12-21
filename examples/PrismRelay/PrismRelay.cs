namespace Masrah.Examples;

/// <summary>Turn the optical elements until every receiver has exactly its requested color.</summary>
public sealed partial class PrismRelay : Scene, IControlInput
{
    private const string Bench = "relay";
    partial void Project(Frame f, Layout layout, float time, float since, ref bool rendered);
    private const int LevelBase = 100;
    private const int HintButton = -1, UndoButton = -2, ResetButton = -3, NextButton = -4, RulesButton = -5;
    private RelayBoard? board;
    private BenchArt? art;
    private int selected, lastTurn = -1;
    private double turnedAt = double.NegativeInfinity;
    private bool hint, film, held, rules;
    private int cleared;
    private int level;
    private bool Complete => cleared == (1 << RelayBoard.LevelCount) - 1;

    public PrismRelay(int level = 1, bool film = false)
    {
        this.level = level;
        this.film = film;
    }

    public RelayBoard Board
    {
        get
        {
            if (board is null) Load(level);
            return board!;
        }
    }
    public int Selected => selected;
    public Stage Create() => Masrah.Stage.Create().WithMouse().WithAdaptiveQuality().EnableDiagnostics().AddScene(this).Intercept(Intercept);
    public override void Leave() => art = null;

    public override void Enter()
    {
        if (board is null) Load(level);
    }

    internal void Load(int number)
    {
        level = number;
        board = new RelayBoard(number);
        ResetCursor();
    }

    private void ResetCursor()
    {
        selected = Board.Level == 1 ? Board.Hint() : Board.Rotors[0];
        lastTurn = -1;
        turnedAt = double.NegativeInfinity;
        hint = false;
    }

    private void Turn(int index, double time)
    {
        if (!Board.Turn(index)) return;
        hint = false;
        selected = lastTurn = index;
        turnedAt = time;
        if (Board.Solved) cleared |= 1 << (Board.Level - 1);
    }

    private void Act(int action)
    {
        film = false;
        switch (action)
        {
            case RulesButton: rules = !rules; break;
            case >= LevelBase: Load(action - LevelBase + 1); break;
            case HintButton:
                if (!Board.Solved) { selected = Board.Hint(); hint = true; }
                break;
            case UndoButton:
                var undone = Board.Undo();
                if (undone < 0) return;
                selected = lastTurn = undone;
                turnedAt = double.NaN;
                hint = false;
                break;
            case ResetButton:
                Board.Reset();
                ResetCursor();
                break;
            case NextButton:
                if (!Board.Solved) break;
                if (Complete)
                {
                    cleared = 0;
                    Load(1);
                    break;
                }
                // Skip previously completed rooms, even when solved out of order.
                var next = level % RelayBoard.LevelCount;
                while ((cleared & (1 << next)) != 0) next = (next + 1) % RelayBoard.LevelCount;
                Load(next + 1);
                break;
            default: Turn(action, double.NaN); break;
        }
    }

    // Choose the closest mirror in the requested direction, preferring straight
    // lines. Tab is also available for cycling through every controllable piece.
    private void Move(int dx, int dy)
    {
        var nearest = selected;
        var best = int.MaxValue;
        foreach (var pos in Board.Rotors)
        {
            var x = pos % RelayBoard.Columns - selected % RelayBoard.Columns;
            var y = pos / RelayBoard.Columns - selected / RelayBoard.Columns;
            var ahead = dx * x + dy * y;
            if (ahead <= 0) continue;
            var score = ahead + 3 * Math.Abs(dy * x - dx * y);
            if (score < best) { nearest = pos; best = score; }
        }
        if (nearest != selected) { selected = nearest; hint = false; }
    }

    internal bool Intercept(InputEvent input)
    {
        if (input is not KeyInput k || k.Alt || k.Control) return false;
        // A batch of keys can arrive before the scene's first Draw.
        if (board is null) Load(level);
        if (rules)
        {
            if (k.Key is ConsoleKey.I or ConsoleKey.Escape or ConsoleKey.Enter) rules = false;
            else if (k.Key == ConsoleKey.Q) Stage.Quit();
            return true;
        }
        if (Stage.Quality.Handle(k, toggle: false)) return true;
        switch (k.Key)
        {
            case ConsoleKey.P: Stage.Paused = !Stage.Paused; return true;
            case ConsoleKey.Q: Stage.Quit(); return true;
            case ConsoleKey.Tab:
                var rotors = Board.Rotors;
                selected = rotors[(rotors.IndexOf(selected) + (k.Shift ? rotors.Length - 1 : 1)) % rotors.Length];
                hint = false;
                break;
            case ConsoleKey.LeftArrow: Move(-1, 0); break;
            case ConsoleKey.RightArrow: Move(1, 0); break;
            case ConsoleKey.UpArrow: Move(0, -1); break;
            case ConsoleKey.DownArrow: Move(0, 1); break;
            case ConsoleKey.Enter: Act(Board.Solved ? NextButton : selected); break;
            case ConsoleKey.Spacebar: Act(selected); break;
            case ConsoleKey.H: Act(HintButton); break;
            case ConsoleKey.I: Act(RulesButton); break;
            case ConsoleKey.Backspace or ConsoleKey.U: Act(UndoButton); break;
            case ConsoleKey.R: Act(ResetButton); break;
            case >= ConsoleKey.D1 and <= ConsoleKey.D8: Load(k.Key - ConsoleKey.D0); break;
            case >= ConsoleKey.NumPad1 and <= ConsoleKey.NumPad8: Load(k.Key - ConsoleKey.NumPad0); break;
            default: return false;
        }
        film = false;
        return true;
    }

    bool IControlInput.Handle(InputEvent input, ControlContext context)
    {
        if (input is not MouseInput { Kind: MouseKind.Press, Button: 0 } || !context.Hit) return false;
        Act(rules ? RulesButton : context.Index);
        return true;
    }

    // Only --film plays itself. Advance by absolute time so that individual
    // --time snapshots and continuous recordings show the same moves.
    private void Replay(double now)
    {
        var t = now % 20;
        var (room, start) = t < 4 ? (1, 0) : t < 10 ? (4, 4) : (8, 10);
        if (level != room) Load(room);
        var moves = Math.Min(Board.Par, (int)((t - start) / 1.25));
        if (moves < Board.Moves) Load(room);
        while (!Board.Solved && Board.Moves < moves)
            Turn(Board.Hint(), now - t + start + (Board.Moves + 1) * 1.25);
        if (!Board.Solved) selected = Board.Hint();
        cleared = (room > 1 ? 1 : 0) | (room > 4 ? 8 : 0) | (Board.Solved ? 1 << (room - 1) : 0);
    }

    public override void Draw(Frame f)
    {
        if (film) Replay(f.Seconds);
        if (double.IsNaN(turnedAt)) turnedAt = f.Seconds;
        if (f.Paused && !film) turnedAt = double.NegativeInfinity;
        if (f.Bounds.Width < 32 || f.Bounds.Height < 12)
        {
            f.Text(f.Bounds, "PRISM RELAY / resize to 32 x 12");
            return;
        }
        var layout = Layout.Fit(f.Bounds);
        var time = (float)(f.Seconds % 15);
        var since = f.Paused ? 10f : (float)(f.Seconds - turnedAt);
        f.Input.Register(Bench, layout.Grid, this);
        bool projected = false;
        Project(f, layout, time, since, ref projected);
        if (!projected && (f.Canvas.Ascii || layout.TileHeight < 3 || layout.TileWidth < 6))
            DrawSymbols(f, layout, time);
        else if (!projected)
        {
            var layer = f.Artwork(layout.Grid, level: rules ? Quality.Cells : null);
            BenchArt.Draw(ref art, layer, layout.TileWidth, layout.TileHeight, Board, time, lastTurn, since);
        }
        DrawInterface(f, layout, projected);
        if (rules) DrawRules(f);
        if (!f.Paused && (film || !Board.Solved || since < 1.4f)) f.RequestNextFrame();
        if (!held && f.Paused) f.RedrawAfter(80.Milliseconds());
        held = f.Paused;
    }
}
