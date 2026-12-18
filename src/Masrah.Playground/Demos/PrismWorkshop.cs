using Masrah.Examples;
using Masrah.Workspaces;

namespace Masrah.Playground;

/// <summary>Build a circuit. A stroke is one undo step; testing never edits the original.</summary>
public sealed class PrismWorkshop : Scene, IControlInput
{
    private const string Id = "workshop";
    private const string Tiles = RelayBoard.Tools;
    private static readonly string[] Names = ["Erase", "Mirror /", "Mirror \\", "Split /", "Split \\", "Stop", "Mix", "Red >", "Green >", "Blue >",
        "Red", "Green", "Yellow", "Blue", "Magenta", "Cyan", "White"];
    private readonly Stack<string> undo = new(), redo = new();
    private readonly CommandMap commands;
    private readonly CommandPalette palette;
    private readonly SplitPane tray;
    private RelayBoard? board;
    private BenchArt? art;
    private string? before;
    private string notice = "Paint or drag a tile. T tests the circuit.";
    private int brush = 1, cursor = 42;
    private Rect grid;
    private int dx, dy;
    public bool Testing { get; private set; }
    public RelayBoard Board => board ??= new(1);
    public string Code => Board.Share();
    public bool CapturesPointer => true;

    public PrismWorkshop()
    {
        tray = new("tool-width", Edge.Left, 19, new View(19, 20, DrawTray)) { Minimum = 12, Reserve = 40, HideBelow = 78 };
        commands = new(
            Command.Create("test", "Test / edit", Test).Shortcut("T"),
            Command.Create("undo", "Undo", Undo).Shortcut("U"),
            Command.Create("redo", "Redo", () => Restore(redo, undo)).Shortcut("Y").When(() => !Testing && redo.Count > 0),
            Command.Create("hint", "Hint", Hint).Shortcut("H").When(() => Testing),
            Command.Create("paint", "Next tool", () => brush = (brush + 1) % Tiles.Length).Shortcut("B").When(() => !Testing),
            Command.Create("clear", "Clear bench", () => Import("PR1:" + new string('.', 54))).Shortcut("N").When(() => !Testing));
        palette = commands.Palette("bench-commands");
    }
    private void Test()
    {
        EndStroke();
        if (Testing) { Testing = false; Board.Reset(); notice = "Returned to the saved layout."; return; }
        if (!Board.Solvable || Board.Solved) { notice = "Design an unsolved circuit with a solution first."; return; }
        Testing = true;
        cursor = Board.Rotors[0];
        notice = "Space turns a mirror. H suggests a shortest move.";
    }
    private void Hint() { if (Board.Hint() is var cell && cell >= 0) cursor = cell; }
    private void EndStroke()
    {
        if (before != null && before != Code) { undo.Push(before); redo.Clear(); }
        before = null;
    }
    private void Undo()
    {
        if (Testing) { if (Board.Undo() is var pos && pos >= 0) cursor = pos; return; }
        EndStroke();
        Restore(undo, redo);
    }
    private void Restore(Stack<string> from, Stack<string> to)
    {
        if (!from.TryPop(out var state)) return;
        to.Push(Code);
        board = RelayBoard.Import(state);
        notice = "Layout restored.";
    }
    private void Import(string code)
    {
        try
        {
            var next = RelayBoard.Import(code);
            before ??= Code;
            board = next;
            notice = "Design loaded. Undo with U.";
            EndStroke();
        }
        catch (FormatException ex) { notice = ex.Message; }
    }
    private void Paint(int pos, char tile)
    {
        cursor = pos;
        if (Testing) { Board.Turn(pos); return; }
        if (Board.Tile(pos) == tile) return;
        var cells = Code.ToCharArray();
        cells[pos + 4] = tile;
        try { board = RelayBoard.Import(new(cells)); notice = "Paste a PR1: code to load another layout."; }
        catch (FormatException e) { notice = e.Message; }
    }
    public bool Handle(InputEvent input, ControlContext context)
    {
        if (input is PasteInput paste && !Testing) { Import(paste.Text); return true; }
        if (input is MouseInput { Button: 0 } m)
        {
            if (m.Kind == MouseKind.Press)
            {
                EndStroke();
                if (!Testing) before = Code;
                if (context.Index >= 100) { brush = context.Index - 100; return true; }
            }
            if (grid.Contains(m.X, m.Y) && (m.Kind == MouseKind.Press || before != null && !Testing))
                Paint((m.Y - grid.Y) / dy * 9 + (m.X - grid.X) / dx, Tiles[brush]);
            if (m.Kind == MouseKind.Release) EndStroke();
            return true;
        }
        if (input is not KeyInput k) return false;
        EndStroke();
        switch (k.Key)
        {
            case ConsoleKey.LeftArrow: cursor += cursor % 9 == 0 ? 8 : -1; break;
            case ConsoleKey.RightArrow: cursor += cursor % 9 == 8 ? -8 : 1; break;
            case ConsoleKey.UpArrow: cursor = (cursor + 45) % 54; break;
            case ConsoleKey.DownArrow: cursor = (cursor + 9) % 54; break;
            case ConsoleKey.Spacebar or ConsoleKey.Enter or ConsoleKey.Delete:
                if (!Testing) before = Code;
                Paint(cursor, k.Key == ConsoleKey.Delete ? '.' : Tiles[brush]);
                EndStroke();
                break;
            case ConsoleKey.P: palette.Open(); break;
            case >= ConsoleKey.D1 and <= ConsoleKey.D8 when !Testing: Import(new RelayBoard(k.Key - ConsoleKey.D0).Share()); break;
            default: return false;
        }
        return true;
    }
    private void DrawTray(Frame f, Rect area)
    {
        f.Text(area, "OPTICS", f.Theme.Primary, CellStyle.Bold);
        for (var i = 0; i < Tiles.Length; i++)
        {
            var row = area.Row(i + 1);
            if (row.IsEmpty) break;
            var active = i == brush;
            if (active) f.Canvas.Fill(row, f.Theme.Accent);
            f.Text(row, $" {Tiles[i]}  {Names[i]}", active ? f.Theme.Background : f.Theme.Text);
            if (!Testing) f.Canvas.Register(row, Id, 100 + i);
        }
    }
    public override void Draw(Frame f)
    {
        if (f.Bounds.Width < 32 || f.Bounds.Height < 13) { f.Text(f.Bounds, "PRISM WORKSHOP / 32 x 13"); return; }
        f.UseCommands(commands);
        var c = f.Canvas;
        var t = f.Theme;
        f.Text(f.Bounds.Row(0), $" PRISM WORKSHOP  /  {(Testing ? "PLAYTEST" : "DESIGN")}    {Board.Powered}/{Board.GoalCount} LIT    {(Board.Solved ? "ONLINE" : !Board.Solvable ? "NO SOLUTION" : $"PAR {Board.Par}   {Board.SolutionCount} SOLUTIONS")}", t.Primary, CellStyle.Bold);
        f.Text(f.Bounds.Row(1), $" B  {Tiles[brush]} {Names[brush]}   /   {(char)('A' + cursor % 9)}{cursor / 9 + 1}", t.Accent);
        f.Input.Register(Id, f.Bounds, this);
        var region = tray.Arrange(f, f.Bounds.Row(2, c.Height - 6).Inset(1, 0));
        dy = Math.Max(1, Math.Min(region.Height / 6, region.Width / 18));
        dx = Math.Max(3, Math.Min(region.Width / 9, dy * 3));
        grid = region.Center(dx * 9, dy * 6);
        if (dy >= 3 && dx >= 6 && !c.Ascii)
        {
            if (art == null || art.Width != grid.Width || art.Height != grid.Height) art = new BenchArt(dx, dy);
            art.Draw(f, grid, Board, (float)(f.Seconds % 15), -1, 2);
            if (!f.Paused && !Board.Solved) f.RequestNextFrame();
        }
        else
        {
            for (var i = 0; i < 54; i++)
            {
                var x = grid.X + i % 9 * dx;
                var y = grid.Y + i / 9 * dy;
                var beam = Board.Arm(i, 0) | Board.Arm(i, 2);
                if (beam != 0) c.HorizontalLine(x, y + dy / 2, dx, BenchArt.Ink(beam), '-');
                var vertical = Board.Arm(i, 1) | Board.Arm(i, 3);
                if (vertical != 0) for (var j = 0; j < dy; j++) c.Set(x + dx / 2, y + j, '|', BenchArt.Ink(vertical));
            }
        }
        for (var i = 0; i < 54; i++)
        {
            var area = new Rect(grid.X + i % 9 * dx, grid.Y + i / 9 * dy, dx, dy);
            c.Register(area, Id, i);
            var tile = Board.Tile(i);
            var y = area.Y + dy / 2;
            if (tile != '.' || i == cursor) c.Set(area.X + dx / 2, y, tile, i == cursor ? t.Accent : t.Text, t.Panel, CellStyle.Bold);
            if (i != cursor) continue;
            c.Set(area.X, y, '[', t.Accent);
            c.Set(area.Right - 1, y, ']', t.Accent);
        }
        f.Text(f.Bounds.Row(c.Height - 4), Testing && Board.Solved ? $" CIRCUIT ONLINE / {Board.Moves} moves, par {Board.Par}. T to edit." : " " + notice, t.Success);
        f.Text(f.Bounds.Row(c.Height - 3), Code, t.Muted);
        f.Text(f.Bounds.Row(c.Height - 2), " Arrows move   Space paint/turn   B tool   Delete erase   1-8 templates   P commands", t.Text);
        f.Text(f.Bounds.Row(c.Height - 1), " T test/edit   H hint   U undo   Y redo   N clear   Paste code to import", t.Accent);
        f.Center(palette);
    }
}
