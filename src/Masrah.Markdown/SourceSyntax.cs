using System.Text.RegularExpressions;

namespace Masrah.Markdown;

/// <summary>Source styling is independent of rendered Markdown. Incomplete markup, delimiters,
/// spaces and link destinations always remain literal, including during an edit.</summary>
internal sealed class SourceSyntax(SourceLines lines)
{
    private static readonly Regex Inline = new(
        @"`+[^`\n]*`+|\*\*[^*]+\*\*|__[^_]+__|~~[^~]+~~|\*[^*]+\*|_[^_]+_|!?\[[^\]]*\]|\([^)]*\)|https?://\S+|<[^>]+>|\$[^$]+\$|\||\*\*|~~",
        RegexOptions.NonBacktracking);
    private static readonly Regex Code = new(
        "//.*|#.*|\"[^\"]*\"|'[^']*'|[0-9]+|\\b(?:var|using|await|async|new|class|public|private|static|return|let|const|function|if|else|for|void|def|import|true|false|null|string|int|bool)\\b",
        RegexOptions.NonBacktracking);
    private readonly List<(bool Inside, bool Fence, char Delimiter, int Length)> states = [];
    private char delimiter;
    private int length;

    public void Invalidate(int first)
    {
        if (first >= states.Count) return;
        states.RemoveRange(first, states.Count - first);
        delimiter = first == 0 ? default : states[^1].Delimiter;
        length = first == 0 ? 0 : states[^1].Length;
    }

    private (bool Inside, bool Fence) State(int line)
    {
        while (states.Count <= line)
        {
            var text = lines[states.Count].AsSpan().TrimStart();
            bool inside = delimiter != 0, fence = false;
            if (text.Length >= 3 && text[0] is '`' or '~')
            {
                int count = 1;
                while (count < text.Length && text[count] == text[0]) count++;
                if (!inside && count >= 3) { delimiter = text[0]; length = count; fence = true; }
                else if (delimiter == text[0] && count >= length && text[count..].Trim().IsEmpty) { delimiter = default; fence = true; }
            }
            states.Add((inside, fence, delimiter, length));
        }
        return (states[line].Inside, states[line].Fence);
    }

    internal readonly record struct Paint(Rgb Ink, CellStyle Style = CellStyle.None);

    internal Paint[] Color(int number, string text, Theme theme)
    {
        var (inside, fence) = State(number - 1);
        var result = new Paint[text.Length];
        var normal = new Paint(Rgb.Lerp(theme.Muted, theme.Text, .76));
        result.AsSpan().Fill(normal);
        var body = text.AsSpan().TrimStart();
        int first = text.Length - body.Length;
        if (body.IsEmpty) return result;
        if (fence)
        {
            result.AsSpan().Fill(new(theme.Accent, CellStyle.Bold));
            return result;
        }
        if (!inside)
        {
            if (body[0] == '#')
            {
                int n = 1;
                while (n < body.Length && body[n] == '#') n++;
                if (n <= 6 && (n == body.Length || body[n] == ' '))
                {
                    result.AsSpan(first, n).Fill(new(theme.Accent, CellStyle.Bold));
                    result.AsSpan(first + n).Fill(new(theme.Primary, CellStyle.Bold));
                }
            }
            if (body[0] is '-' or '>' or '+' or '*' && (body.Length == 1 || body[1] == ' '))
                result[first] = new(theme.Success, CellStyle.Bold);
            if (body.StartsWith("---") || body.StartsWith("|---")) result.AsSpan(first).Fill(new(theme.Muted));
        }
        foreach (Match match in (inside ? Code : Inline).Matches(text))
        {
            char marker = text[match.Index];
            var color = inside ? marker switch
            {
                '#' or '/' => new Paint(theme.Muted, CellStyle.Italic),
                '\'' or '"' => new Paint(theme.Success),
                _ when char.IsDigit(marker) => new Paint(theme.Accent),
                _ => new Paint(theme.Secondary, CellStyle.Bold)
            } : marker switch
            {
                '`' or '$' => new Paint(theme.Accent),
                '[' or '!' => new Paint(theme.Primary, CellStyle.Underline),
                '(' when match.Index == 0 || text[match.Index - 1] != ']' => normal,
                '(' or 'h' => new Paint(theme.Success),
                '*' or '_' => new Paint(theme.Secondary, text[match.Index + 1] == marker ? CellStyle.Bold : CellStyle.Italic),
                '~' => new Paint(theme.Danger, CellStyle.Strikethrough),
                '|' => new Paint(theme.Muted),
                _ => new Paint(theme.Secondary)
            };
            result.AsSpan(match.Index, match.Length).Fill(color);
        }
        return result;
    }
}
