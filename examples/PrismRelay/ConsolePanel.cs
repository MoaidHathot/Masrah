namespace Masrah.Examples;

public sealed partial class PrismRelay
{
    private static readonly Rgb Paper = Rgb.Hex(0x10192e), Muted = Rgb.Hex(0x90a6c6), Edge = Rgb.Hex(0x315274),
        Mint = Rgb.Hex(0x52ffe4), Gold = Rgb.Hex(0xffcf55), Blue = Rgb.Hex(0x65bfff), Violet = Rgb.Hex(0xc791ff);
    private static readonly string[] Names = ["Off", "Red", "Green", "Yellow", "Blue", "Magenta", "Cyan", "White"];
    private static readonly string[] Numbers = Enumerable.Range(1, RelayBoard.LevelCount).Select(i => $" {i} ").ToArray();
    private Readout? readout;

    // Rebuild text only on a game action. Animated packets don't reformat the
    // scoreboard, split the instructions into lines, or allocate status strings.
    private sealed class Readout(RelayBoard board, int selected, bool hint, string status, bool complete)
    {
        public readonly (RelayBoard, int, int, int, bool, string, bool) Key = (board, board.Orientation, board.Moves, selected, hint, status, complete);
        public readonly string Title = board.Title.ToUpperInvariant();
        public readonly string Heading = $"PRISM RELAY  {board.Level:D2}/{RelayBoard.LevelCount:D2}  {board.Title}";
        public readonly string Room = $"ROOM {board.Level:D2} / {RelayBoard.LevelCount:D2}";
        public readonly string Counts = $"RECEIVERS          {board.Powered} / {board.GoalCount}";
        public readonly string Scores = $"TURNS {board.Moves,3}       PAR {board.Par,3}";
        public readonly string Compact = $"{status}  Lit {board.Powered}/{board.GoalCount}  Turns {board.Moves}  Par {board.Par}";
        public readonly string Badge = $"// {status}";
        public readonly string Status = complete ? "ALL RELAYS ONLINE" : "CIRCUIT ONLINE";
        public readonly string Next = complete ? "ENTER  /  REPLAY" : "ENTER  /  NEXT";
        public readonly string Action = board.Solved ? (complete ? "ALL RELAYS ONLINE / Enter: replay" : "CIRCUIT ONLINE / Enter: next")
            : hint ? $"HINT  /  Turn {Address(selected)} with Space or click it."
            : $"{Address(selected)}  /  {(board.Tile(selected) is 'S' or 'Z' ? "SPLITTER" : "MIRROR")}   /   Click or press Space to turn";
        public readonly IReadOnlyList<string> Lesson = DisplayText.Wrap(board.Lesson, 24);
        public readonly (string Label, string State)[] Goals = board.Targets.ToArray().Select(sink =>
        {
            var need = board.Target(sink);
            var got = board.Received(sink);
            return ($"{Address(sink)}   {RelayBoard.Letter(need)}  {Names[need]}",
                got == need ? " LOCKED" : got == 0 ? "   DARK" : $"  GOT {RelayBoard.Letter(got)}");
        }).ToArray();
    }

    private readonly record struct Layout(Rect Grid, int TileWidth, int TileHeight, Rect Panel, bool Tall)
    {
        public Rect Tile(int pos) => new(Grid.X + pos % RelayBoard.Columns * TileWidth,
            Grid.Y + pos / RelayBoard.Columns * TileHeight, TileWidth, TileHeight);

        public static Layout Fit(Rect bounds)
        {
            var side = bounds.Width >= 99 && bounds.Height >= 30 ? 31 : 0;
            var tall = bounds.Width >= 106 && bounds.Height >= 34;
            var cols = (bounds.Width - 5 - side) / RelayBoard.Columns;
            var rows = Math.Min((bounds.Height - (tall ? 10 : 6)) / RelayBoard.Rows, (cols + 1) / 2);
            cols = Math.Min(cols, 3 * rows);
            var width = cols * RelayBoard.Columns;
            var height = rows * RelayBoard.Rows;
            var grid = new Rect((bounds.Width - side - width + 2) / 2,
                (bounds.Height - height + (tall ? 2 : 0)) / 2, width, height);
            return new(grid, cols, rows, new(grid.Right + 3, grid.Y - 1, side - 3, grid.Height + 2), tall);
        }
    }

    private static string Address(int i) => $"{(char)('A' + i % RelayBoard.Columns)}{i / RelayBoard.Columns + 1}";

    private void DrawInterface(Frame f, Layout layout, bool projected)
    {
        var c = f.Canvas;
        var g = layout.Grid;
        var wide = !layout.Panel.IsEmpty;
        var color = Board.Solved ? Mint : Gold;
        var status = Board.Solved ? "ONLINE" : f.Paused ? "HOLD" : film ? "REPLAY" : "LIVE";
        if (readout is null || readout.Key != (Board, Board.Orientation, Board.Moves, selected, hint, status, Complete))
            readout = new(Board, selected, hint, status, Complete);
        if (layout.Tall && !c.Ascii)
        {
            if (!projected) PixelFont.Draw(c, g.X - 1, 0, "PRISM RELAY", Themes.Synthwave, 0, shadow: false);
            else for (int row = 0; row < 5; row++) c.Row(row).Slice(g.X - 1, 66).Clear();
            c.Text(g.X + 67, 2, readout.Badge, color, CellStyle.Bold);
            c.Text(g.X + 67, 3, Board.Solved ? Board.Moves == Board.Par ? "PERFECT ROUTE" : "ROUTE COMPLETE"
                : "Match every receiver color", Board.Solved ? Mint : Muted, maxWidth: c.Width - g.X - 68);
        }
        else
        {
            c.Text(1, 0, readout.Heading, Mint, CellStyle.Bold, c.Width - 1);
            c.Text(1, 1, readout.Compact, color,
                maxWidth: c.Width - (c.Width > 75 ? 40 : 1));
        }

        c.Box(new(g.X - 1, g.Y - 1, g.Width + 2, g.Height + 2), Board.Solved ? Mint : Edge, style: BoxStyle.Rounded);
        for (var col = 0; col < RelayBoard.Columns; col++)
            c.Set(g.X + col * layout.TileWidth + layout.TileWidth / 2, g.Y - 1, (char)('A' + col),
                col == selected % RelayBoard.Columns ? color : Muted);
        for (var row = 0; row < RelayBoard.Rows; row++)
            c.Set(g.X - 2, g.Y + row * layout.TileHeight + layout.TileHeight / 2, (char)('1' + row),
                row == selected / RelayBoard.Columns ? color : Muted);

        // Preserve single-letter labels even in truecolor: the puzzle is playable
        // without distinguishing colors. The same hit rectangles back both views.
        for (var i = 0; i < RelayBoard.Columns * RelayBoard.Rows; i++)
        {
            var tile = Board.Tile(i);
            var area = layout.Tile(i);
            if (projected)
            {
                if (!Board.Solved && tile is '/' or '\\' or 'S' or 'Z') c.Register(area, Bench, i);
                continue;
            }
            var x = area.X + area.Width / 2;
            var y = area.Y + area.Height / 2;
            if (tile is '/' or '\\' or 'S' or 'Z')
            {
                if (!Board.Solved) c.Register(area, Bench, i);
                if (Board.Solved || (i != selected && !area.Contains(f.Input.MouseX, f.Input.MouseY))) continue;
                var ink = i == selected ? Gold : Mint;
                if (area.Height < 3 || c.Ascii || area.Width < 6)
                {
                    if (area.Width >= 4 || tile is '/' or '\\') c.Set(area.X, y, '[', ink);
                    c.Set(area.Right - 1, y, ']', ink);
                }
                else
                {
                    c.Set(area.X, area.Y, '┏', ink);
                    c.Set(area.Right - 1, area.Y, '┓', ink);
                    c.Set(area.X, area.Bottom - 1, '┗', ink);
                    c.Set(area.Right - 1, area.Bottom - 1, '┛', ink);
                    if (area.Width > 6)
                    {
                        c.Set(area.X + 1, area.Y, '━', ink);
                        c.Set(area.Right - 2, area.Y, '━', ink);
                        c.Set(area.X + 1, area.Bottom - 1, '━', ink);
                        c.Set(area.Right - 2, area.Bottom - 1, '━', ink);
                    }
                }
            }
            else if (char.IsAsciiLetter(tile))
            {
                var receiver = Board.Target(i) > 0;
                var channel = receiver ? Board.Target(i) : Board.Beam(i, 0);
                var powered = Board.Received(i) == channel;
                var lit = !receiver || powered;
                var tint = BenchArt.Ink(channel);
                c.Set(x, y, RelayBoard.Letter(channel), lit ? Paper : tint, lit ? tint : Paper, CellStyle.Bold);
                if (!receiver) c.Set(x + 1, y, '>', Paper, tint, CellStyle.Bold);
                else if (powered) c.Set(x - 1, y, c.Ascii ? '*' : '✓', Paper, tint, CellStyle.Bold);
            }
            else if (tile == '+') c.Set(x, y, '+', Rgb.White, Paper, CellStyle.Bold);
        }
        if (wide) Sidebar(f, layout.Panel, readout);
        var footer = g.Bottom + 1;
        var message = Board.Solved || hint || wide ? readout.Action : Board.Lesson;
        c.Text(g.X - 1, footer, message, Board.Solved ? Mint : Gold,
            CellStyle.Bold, c.Width - g.X + 1);
        if (Board.Solved) c.Register(new(g.X - 1, footer, message.Length, 1), Bench, NextButton);
        var keys = projected ? "Arrows move   Space turn   H hint   U undo   R reset   1-8 room   I rules   P hold   X x-ray"
            : c.Width >= 100 ? "Arrows/Tab move  Space turn  H hint  U undo  R reset  1-8 room  I rules  P hold  X x-ray  Esc exit"
            : c.Width >= 65 ? "Tab move  Space turn  H hint  U undo  R reset  I rules  1-8 room"
            : "Tab move  Space turn  I rules";
        c.Text(1, c.Height - 1, keys, Muted, maxWidth: c.Width - 1);
    }

    private void Sidebar(Frame f, Rect box, Readout text)
    {
        var c = f.Canvas;
        var body = box.Inset(2, 1);
        c.Box(box, Edge, Paper);
        f.Text(body.Row(0), text.Room, Blue, CellStyle.Bold);
        f.Text(body.Row(1), text.Title, Rgb.White, CellStyle.Bold);
        for (var i = 0; i < RelayBoard.LevelCount; i++)
        {
            var x = body.X + i * 3;
            var ink = (cleared & (1 << i)) != 0 ? Mint : Muted;
            var active = level == i + 1;
            c.Text(x, body.Y + 3, Numbers[i], active ? Paper : ink, CellStyle.Bold, background: active ? Gold : Paper);
            c.Register(new(x, body.Y + 3, 3, 1), Bench, LevelBase + i);
        }

        f.Text(body.Row(5), text.Counts, Mint, CellStyle.Bold);
        var y = 7;
        foreach (var sink in Board.Targets)
        {
            var need = Board.Target(sink);
            var got = Board.Received(sink);
            var tint = BenchArt.Ink(need);
            var goal = text.Goals[y - 7];
            f.Text(body.Row(y), goal.Label, tint, CellStyle.Bold);
            c.Text(body.Right - 7, body.Y + y, goal.State,
                got == need ? Mint : got == 0 ? Muted : Gold);
            y++;
        }
        y++;
        f.Text(body.Row(y++), text.Scores, Gold, CellStyle.Bold);
        c.HorizontalLine(body.X, body.Y + y++, body.Width, Edge);
        if (Board.Solved) f.Text(body.Row(y++), text.Status, Mint, CellStyle.Bold);
        else for (var line = 0; line < text.Lesson.Count; line++) f.Text(body.Row(y++), text.Lesson[line], Rgb.White);
        if (y + 4 <= body.Height - 6)
        {
            f.Text(body.Row(y + 1), "/  Mirror     //  Split", Blue);
            f.Text(body.Row(y + 2), "+  Mix to the right", Violet);
            f.Text(body.Row(y + 3), "#  Block      >  Source", Muted);
        }
        var bottom = body.Bottom;
        if (Board.Solved) Chip(f, new(body.X, bottom - 5, body.Width, 1), text.Next, NextButton, Mint);
        else Chip(f, new(body.X, bottom - 5, body.Width, 1), "H  /  SHOW HINT", HintButton, Gold);
        Chip(f, new(body.X, bottom - 3, 11, 1), "U  UNDO", UndoButton, Blue);
        Chip(f, new(body.X + 12, bottom - 3, 12, 1), "R  RESET", ResetButton, Violet);
        Chip(f, new(body.X, bottom - 1, body.Width, 1), "I  /  HOW TO PLAY", RulesButton, Muted);
    }

    private static void Chip(Frame f, Rect area, string text, int action, Rgb ink)
    {
        var active = area.Contains(f.Input.MouseX, f.Input.MouseY);
        f.Canvas.Fill(area, active ? ink : ink.Scale(.22));
        f.Text(area.Inset(1, 0), text, active ? Paper : ink, CellStyle.Bold);
        f.Canvas.Register(area, Bench, action);
    }

    private static void DrawRules(Frame f)
    {
        var c = f.Canvas;
        c.Hotspots.Clear();
        c.Register(f.Bounds, Bench, RulesButton);
        c.Dim(f.Bounds, .70);
        var box = f.Bounds.Center(54, 18);
        c.Box(box, Mint, Paper, BoxStyle.Double);
        var body = box.Inset(2, 1);
        f.Text(body.Row(0), "PRISM RELAY / HOW TO PLAY", Mint, CellStyle.Bold);
        f.Text(body.Row(1), "Match every ring's color.");
        f.Text(body.Row(2), "Click or Space to turn.", Gold);
        f.Text(body.Row(3), "/   Reflect at 90 degrees", Blue);
        f.Text(body.Row(4), "//  Reflect AND pass through", Violet);
        f.Text(body.Row(5), "+   Mix colors, exit right", Mint);
        f.Text(body.Row(6), "#   Stop a beam", Muted);
        f.Text(body.Row(7), "R+G = Y   R+B = M   G+B = C");
        f.Text(body.Row(8), "R+G+B = W (white)");
        if (body.Height > 10) f.Text(body.Row(9), "Crossings do not mix.");
        if (body.Height > 11) f.Text(body.Row(10), "H hints. U undoes. R resets.");
        if (body.Height > 12) f.Text(body.Row(11), "Par = fewest turns to solve.");
        if (body.Height > 13) f.Text(body.Row(12), "Enter: next after solving.");
        f.Text(body.Row(body.Height - 1), "I, Esc or click to return", Gold, CellStyle.Bold);
    }

    private void DrawSymbols(Frame f, Layout layout, float time)
    {
        var c = f.Canvas;
        for (var pos = 0; pos < RelayBoard.Rows * RelayBoard.Columns; pos++)
        {
            var rect = layout.Tile(pos);
            var x = rect.X + rect.Width / 2;
            var y = rect.Y + rect.Height / 2;
            for (var d = 0; d < 4; d++)
            {
                var ray = Board.Arm(pos, d);
                if (ray == 0) continue;
                var color = BenchArt.Ink(ray);
                if (d is 0 or 2) c.HorizontalLine(d == 0 ? x : rect.X, y, d == 0 ? rect.Right - x : x - rect.X + 1, color, '-');
                else for (var row = d == 1 ? y : rect.Y; row < (d == 1 ? rect.Bottom : y + 1); row++) c.Set(x, row, '|', color);
            }
            var tile = Board.Tile(pos);
            if (tile == '.')
            {
                if (Board.Received(pos) == 0) c.Set(x, y, '.', Edge);
                else if (!Board.Solved && (int)(time * 6) % 5 == pos % 5) c.Set(x, y, '*', Rgb.White);
            }
            if (tile is 'S' or 'Z') c.Text(x - 1, y, tile == 'S' ? "//" : @"\\", Violet, CellStyle.Bold);
            if (tile is '/' or '\\') c.Set(x, y, tile, Blue, style: CellStyle.Bold);
            if (tile == '#') c.Set(x, y, '#', Muted);
        }
    }
}
