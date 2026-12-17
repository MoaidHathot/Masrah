using System.Globalization;

namespace Masrah;

/// <summary>A scrollable Markdown subset. The parsed, wrapped runs are reused until the text or width changes.</summary>
public sealed class MarkdownView(string id, string source, int height = 12) : Control(id)
{
    private enum Tone { Text, Heading, Code, Quote, Link }
    private readonly record struct Run(int X, string Text, CellStyle Style, Tone Tone, string? Link);
    private readonly List<List<Run>> lines = [];
    private int layoutWidth, offset;
    private string? previous;
    public string Source { get; set; } = source;
    public override int Width => 60;
    public override int Height => Math.Max(1, height);
    public int Offset => offset;
    public int LineCount => lines.Count;

    public override bool Handle(InputEvent input, ControlContext context) => Click(input) ||
        ListNavigation.Move(input, Math.Max(1, lines.Count - context.Area.Height + 1), context.Area.Height, ref offset);

    public override void Draw(Frame f, Rect area)
    {
        if (area.IsEmpty) return;
        var t = Palette ?? f.Theme;
        var state = Register(f, area);
        if (Source != previous || area.Width != layoutWidth)
        {
            if (Source != previous) offset = 0;
            previous = Source;
            layoutWidth = area.Width;
            Layout();
        }
        offset = Math.Clamp(offset, 0, Math.Max(0, lines.Count - area.Height));
        for (var i = 0; i < area.Height && offset + i < lines.Count; i++)
        {
            var row = area.Row(i);
            foreach (var run in lines[offset + i])
            {
                var ink = run.Tone switch
                {
                    Tone.Heading => state.Focused ? t.Primary : t.Secondary,
                    Tone.Code => t.Accent,
                    Tone.Quote => t.Muted,
                    Tone.Link => t.Primary,
                    _ => t.Text
                };
                f.Text(row.SplitLeft(run.X).Right, run.Text, ink, run.Style, run.Link);
            }
        }
    }

    private void Layout()
    {
        lines.Clear();
        var fenced = false;
        foreach (var raw in DisplayText.Sanitize(Source.ReplaceLineEndings("\n"), keepNewLines: true).Split('\n'))
        {
            if (raw.StartsWith("```", StringComparison.Ordinal)) { fenced = !fenced; continue; }
            lines.Add([]);
            var line = raw;
            var x = 0;
            var style = CellStyle.None;
            var tone = Tone.Text;
            if (fenced) { Append(line, Tone.Code, style); continue; }
            var prefix = line.IndexOf(' ');
            if (prefix is >= 1 and <= 6 && !line.AsSpan(0, prefix).ContainsAnyExcept('#'))
            {
                line = line[(prefix + 1)..];
                style = CellStyle.Bold;
                tone = Tone.Heading;
            }
            else if (line.StartsWith("> ", StringComparison.Ordinal))
            {
                tone = Tone.Quote;
                style = CellStyle.Italic;
            }
            else if (line.StartsWith("* ", StringComparison.Ordinal)) line = "- " + line[2..];

            for (var i = 0; i < line.Length;)
            {
                if (line[i] == '[' && line.IndexOf("](", i + 1, StringComparison.Ordinal) is var end && end > i &&
                    line.IndexOf(')', end + 2) is var close && close > end)
                {
                    var url = line[(end + 2)..close];
                    var link = Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" ? uri.AbsoluteUri : null;
                    Append(line[(i + 1)..end], Tone.Link, style | CellStyle.Underline, link);
                    i = close + 1;
                    continue;
                }
                if (line[i] is '*' or '`')
                {
                    var marker = line[i] == '`' ? "`" : i + 1 < line.Length && line[i + 1] == '*' ? "**" : "*";
                    var stop = line.IndexOf(marker, i + marker.Length, StringComparison.Ordinal);
                    if (stop > i + marker.Length)
                    {
                        var effect = marker switch { "**" => CellStyle.Bold, "*" => CellStyle.Italic, _ => CellStyle.None };
                        Append(line[(i + marker.Length)..stop], marker == "`" ? Tone.Code : tone, style | effect);
                        i = stop + marker.Length;
                        continue;
                    }
                }
                var next = i + 1;
                while (next < line.Length && line[next] is not ('[' or '`' or '*')) next++;
                Append(line[i..next], tone, style);
                i = next;
            }

            void Append(string value, Tone color, CellStyle format, string? link = null)
            {
                for (var i = 0; i < value.Length;)
                {
                    var end = value.IndexOf(' ', i);
                    if (end < 0) end = value.Length;
                    if (end == i)
                    {
                        if (x == layoutWidth) { lines.Add([]); x = 0; }
                        else if (x > 0 || fenced) x++;
                        i++;
                        continue;
                    }
                    var word = value[i..end];
                    var width = DisplayText.Width(word);
                    if (x > 0 && x + width > layoutWidth) { lines.Add([]); x = 0; }
                    if (width <= layoutWidth)
                    {
                        lines[^1].Add(new(x, word, format, color, link));
                        x += width;
                    }
                    else
                    {
                        var elements = StringInfo.GetTextElementEnumerator(word);
                        while (elements.MoveNext())
                        {
                            var glyph = elements.GetTextElement();
                            var cells = DisplayText.GraphemeWidth(glyph);
                            if (x + cells > layoutWidth && x > 0) { lines.Add([]); x = 0; }
                            lines[^1].Add(new(x, glyph, format, color, link));
                            x += cells;
                        }
                    }
                    i = end;
                }
            }
        }
    }
}
