using Masrah;

var player = 0;
var target = 7;
var score = 0;
return await Starter.Run(args, f =>
{
    foreach (var key in f.Input.Events.OfType<KeyInput>())
    {
        player += key.Key switch { ConsoleKey.LeftArrow => -1, ConsoleKey.RightArrow => 1, _ => 0 };
        player = Math.Clamp(player, 0, 15);
        if (player == target) { score++; target = (target + 11) % 16; }
    }
    var board = f.Bounds.Center(32, 4);
    f.Text(board, $"Catch stars!    Score: {score}");
    f.Canvas.Set(board.X + target, board.Y + 2, '*', f.Theme.Accent);
    f.Canvas.Set(board.X + player, board.Y + 2, '@', f.Theme.Primary);
    f.Text(board.Row(3), "Left / right    Esc exit");
});
