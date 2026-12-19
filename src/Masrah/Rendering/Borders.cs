namespace Masrah;

public sealed partial class Canvas
{
    // Left=1, up=2, right=4, down=8. The most recent stroke sets the junction weight.
    private const string LightLines = " ─│┘──└┴│┐│┤┌┬├┼";
    private const string BoldLines = " ━┃┛━━┗┻┃┓┃┫┏┳┣╋";
    private const string DoubleLines = " ═║╝══╚╩║╗║╣╔╦╠╬";
    private static int Edges(char c) => c switch
    {
        '─' or '━' or '═' or '-' => 5,
        '│' or '┃' or '║' or '|' => 10,
        '╭' => 12,
        '╮' => 9,
        '╯' => 3,
        '╰' => 6,
        '+' => 15,
        _ => Math.Max(0, Math.Max(LightLines.IndexOf(c), Math.Max(BoldLines.IndexOf(c), DoubleLines.IndexOf(c))))
    };
    public void JoinedBox(Rect area, Rgb border, Rgb? background = null, BoxStyle style = BoxStyle.Square)
    {
        if (area.Width < 2 || area.Height < 2) return;
        if (background is { } fill) Fill(area.Inset(1, 1), fill);
        var glyphs = style switch { BoxStyle.Heavy => BoldLines, BoxStyle.Double => DoubleLines, _ => LightLines };
        void Stroke(int x, int y, int edges)
        {
            if (!Visible(x, y)) return;
            var mask = edges | Edges(this[x, y].Glyph);
            var glyph = Ascii ? mask switch { 5 => '-', 10 => '|', _ => '+' } :
                style == BoxStyle.Rounded ? mask switch { 3 => '╯', 6 => '╰', 9 => '╮', 12 => '╭', _ => glyphs[mask] } : glyphs[mask];
            Set(x, y, glyph, border, background);
        }
        for (var x = Math.Max(Clip.X, area.X + 1); x < Math.Min(Clip.Right, area.Right - 1); x++)
        { Stroke(x, area.Y, 5); Stroke(x, area.Bottom - 1, 5); }
        for (var y = Math.Max(Clip.Y, area.Y + 1); y < Math.Min(Clip.Bottom, area.Bottom - 1); y++)
        { Stroke(area.X, y, 10); Stroke(area.Right - 1, y, 10); }
        Stroke(area.X, area.Y, 12); Stroke(area.Right - 1, area.Y, 9);
        Stroke(area.X, area.Bottom - 1, 6); Stroke(area.Right - 1, area.Bottom - 1, 3);
    }
}
