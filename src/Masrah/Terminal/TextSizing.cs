using System.Globalization;
using System.Text;

namespace Masrah;

/// <summary>OSC 66 support is independent of Kitty graphics. Send Query once on a blank
/// alternate screen before first paint. Pass CSI payloads without ESC [ to Accept.</summary>
public sealed class TextSizingProbe
{
    public const string Query = "\u001b7\x1b[H\x1b[6n\x1b]66;w=2; \a\x1b[6n\x1b]66;s=2; \a\x1b[6n\x1b[H\x1b[2K\u001b8";
    private int count, middle;
    public bool? Scale { get; private set; }
    public bool? Width { get; private set; }

    public bool Accept(ReadOnlySpan<char> payload)
    {
        if (count == 3 || !payload.StartsWith("1;") || payload[^1] != 'R' ||
            !int.TryParse(payload[2..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var col)) return false;
        if (count == 0 && col != 1) return false;
        if (++count == 2) { middle = col; Width = col == 3; }
        if (count == 3) Scale = middle is 1 or 3 && col == middle + 2;
        return true;
    }
}

internal readonly record struct SizedRun(Rect Bounds, string Text, Rgb Ink, Rgb Paper, CellStyle Style);

public sealed partial class Canvas
{
    internal readonly List<SizedRun> SizedRuns = [];

    /// <summary>Opt in after a positive scale probe. Returns false for a clipped or oversized
    /// title, so the caller can draw an ordinary line instead. Occlude before drawing over it.</summary>
    public bool TryScaledText(int x, int y, string text, int scale, Rgb ink, Rgb paper, CellStyle style = CellStyle.Bold)
    {
        if (Ascii || scale is < 2 or > 7 || string.IsNullOrEmpty(text) || text.Length > 4096) return false;
        text = DisplayText.Sanitize(text);
        if (Encoding.UTF8.GetByteCount(text) > 4096) return false;
        var bounds = new Rect(x, y, DisplayText.Width(text) * scale, scale);
        if (bounds.IsEmpty || bounds.Intersect(clip) != bounds) return false;
        Occlude(bounds);
        Fill(bounds, paper);
        Text(x, y, text, ink, style, bounds.Width, paper); // plain snapshots and cell-only hosts
        SizedRuns.Add(new(bounds, text, ink, paper, style));
        return true;
    }
}
