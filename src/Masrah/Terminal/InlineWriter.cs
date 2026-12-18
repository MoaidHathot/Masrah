using System.Text;

namespace Masrah;

/// <summary>Owns a region starting on a fresh line. Never erases the screen, uses absolute cursor
/// addresses or replaces the scrollback. Reserve the terminal's last column to avoid autowrap.</summary>
public sealed class InlineWriter(ColorMode colors = ColorMode.TrueColor)
{
    private readonly AnsiWriter encoder = new(colors);
    private readonly StringBuilder output = new();
    private string? previous;
    private int height;
    public string Render(Canvas canvas, string? log = null)
    {
        var next = encoder.Snapshot(canvas).TrimEnd('\r', '\n').ReplaceLineEndings("\r\n");
        if (log == null && next == previous) return "";
        output.Clear();
        output.Append('\r');
        Up(height - 1);
        if (log != null) output.Append("\x1b[2K").Append(DisplayText.Sanitize(log)).Append("\r\n");
        output.Append("\x1b[2K").Append(next.Replace("\r\n", "\r\n\x1b[2K", StringComparison.Ordinal));
        for (var i = canvas.Height; i < height; i++) output.Append("\r\n\x1b[2K");
        Up(height - canvas.Height);
        height = canvas.Height;
        previous = next;
        return output.ToString();
    }
    private void Up(int rows) { if (rows > 0) output.Append("\x1b[").Append(rows).Append('A'); }
    public string Finish() { previous = null; height = 0; return "\x1b[0m\r\n"; }
}
