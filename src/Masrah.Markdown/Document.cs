using System.Globalization;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;

namespace Masrah.Markdown;

/// <summary>A parsed revision. Layout and painting never read files or resolve URLs.</summary>
public sealed class MarkdownDocument
{
    private static readonly MarkdownPipeline Default = new MarkdownPipelineBuilder()
        .UseYamlFrontMatter().UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
        .UseAdvancedExtensions().UseEmojiAndSmiley().UseMathematics().Build();

    public MarkdownDocument(string source, MarkdownPipeline? pipeline = null)
    {
        Source = source;
        Tree = Markdig.Markdown.Parse(source, pipeline ?? Default);
    }

    public string Source { get; }
    public Markdig.Syntax.MarkdownDocument Tree { get; }
    public static MarkdownDocument FromFile(string path) => new(File.ReadAllText(path));
    public MarkdownPage Layout(int columns, MarkdownOptions? options = null) => new(this, columns, options ?? new());
}

/// <summary>Plain text and a logical link target. External navigation is always host policy.</summary>
public readonly record struct MarkdownRun(string Text, Rgb Ink, CellStyle Style = CellStyle.None,
    Rgb? Background = null, string? Link = null);

public sealed record MarkdownImage(string Source, string Alt, string? Link = null);

/// <summary>Area is relative to the row carrying this entry. It can start above that row.
/// This allows looking up a visible crop without scanning any preceding rows.</summary>
public readonly record struct MarkdownPlacement(MarkdownImage Image, Rect Area);

public sealed record MarkdownOptions
{
    public Theme Theme { get; init; } = MarkdownThemes.GitHubDark;
    /// <summary>Maximum columns for the whole page, including code and images. Zero uses the pane.</summary>
    public int ReadingWidth { get; init; }
    /// <summary>Inline media ceiling. Zero lets MarkdownReader adapt it to the viewport.</summary>
    public int MaximumImageRows { get; init; }
    /// <summary>Scale width-limited thumbnails down, or unfold a gallery for enlarged pictures.
    /// MaximumImageRows is the final (already scaled) height limit.</summary>
    public double ImageZoom { get; init; } = 1;
    // Leave room for the caption, a second plate and the surrounding text, even on tall screens.
    public static int AutomaticImageRows(int rows) => Math.Clamp(rows / 3, 6, 18);
    public bool LineNumbers { get; init; } = true;
    public bool Ascii { get; init; }
    public bool ScaledTitles { get; init; }
    /// <summary>Cell height divided by cell width. The fallback block grid uses 2.</summary>
    public double CellAspect { get; init; } = 2;
    /// <summary>Optional metadata lookup; return width / height, null if unknown, or zero to
    /// display just the alt text of an unavailable image. Must not do I/O.</summary>
    public Func<MarkdownImage, double?>? AspectRatio { get; init; }
    /// <summary>Language and text of one expanded code line, yielding styled pieces.</summary>
    public Func<string, string, IReadOnlyList<MarkdownRun>>? Highlight { get; init; }
    /// <summary>Return an illustration for a code fence, diagram, or math block. Null keeps its text.</summary>
    public Func<string, string, MarkdownImage?>? Illustration { get; init; }
}

public static class MarkdownThemes
{
    public static Theme GitHubDark { get; } = new("GitHub Dark", Rgb.Hex(0x0d1117), Rgb.Hex(0x161b22), Rgb.Hex(0x58a6ff),
        Rgb.Hex(0xd2a8ff), Rgb.Hex(0xffa657), Rgb.Hex(0xe6edf3), Rgb.Hex(0x9198a1), Rgb.Hex(0x3fb950), Rgb.Hex(0xd29922), Rgb.Hex(0xf85149));
    public static Theme GitHubLight { get; } = new("GitHub Light", Rgb.Hex(0xffffff), Rgb.Hex(0xf6f8fa), Rgb.Hex(0x0969da),
        Rgb.Hex(0x8250df), Rgb.Hex(0x953800), Rgb.Hex(0x1f2328), Rgb.Hex(0x59636e), Rgb.Hex(0x1a7f37), Rgb.Hex(0x9a6700), Rgb.Hex(0xcf222e));
}

/// <summary>One measured line. Offset is relative to the document, never to the terminal.</summary>
public sealed class MarkdownRow
{
    internal readonly List<MarkdownRun> Pieces = [];
    internal List<MarkdownPlacement>? Images;
    public IReadOnlyList<MarkdownRun> Runs => Pieces;
    public IReadOnlyList<MarkdownPlacement> Media => Images ?? (IReadOnlyList<MarkdownPlacement>)Array.Empty<MarkdownPlacement>();
    public int SourceLine { get; internal set; }
    /// <summary>A second caption or picture row sharing a line on wide displays.</summary>
    public (int Column, int Line)? JoinedSource { get; internal set; }
    public int HeadingLevel { get; internal set; }
    public string? Anchor { get; internal set; }
    public string? Code { get; internal set; }
    public int Offset { get; internal set; }
    public int Width { get; internal set; }
    public Rgb? Background { get; internal set; }
    private string? text;
    public string Text => text ??= string.Concat(Pieces.Select(p => p.Text));
    internal bool Scaled;
    internal string? Join;
    internal int Prefix;
    internal int Used;

    internal void Add(MarkdownRun run)
    {
        if (run.Text.Length == 0) return;
        Pieces.Add(run);
        Used += DisplayText.Width(run.Text);
    }

    internal void Pad(int count, Rgb ink)
    {
        if (count > 0) Add(new(new string(' ', count), ink));
    }
}

internal static class Typesetting
{
    // One soft wrap can span multiple differently styled runs. Never split a surrogate,
    // combining sequence, flag or ZWJ family at the right edge.
    public static List<MarkdownRow> Wrap(IEnumerable<MarkdownRun> runs, int columns, bool verbatim = false)
    {
        int width = Math.Max(1, columns);
        var rows = new List<MarkdownRow>();
        var row = new MarkdownRow { Width = width };
        void Break(string? join)
        {
            rows.Add(row);
            row = new MarkdownRow { Width = width, Join = join };
        }
        foreach (var run in runs)
        {
            var text = DisplayText.Sanitize(run.Text, keepNewLines: true);
            int start = 0;
            void End(int at)
            {
                if (at > start) row.Add(run with { Text = text[start..at] });
                start = at;
            }
            int used = row.Used;
            for (int i = 0; i < text.Length;)
            {
                if (text[i] == '\n') { End(i); start = ++i; Break(null); used = 0; continue; }
                int at = i++;
                bool space = text[at] == ' ';
                while (i < text.Length && text[i] != '\n' && (verbatim || (text[i] == ' ') == space)) i++;
                var token = text.AsSpan(at, i - at);
                int size = token.IndexOfAnyExceptInRange(' ', '~') < 0 ? token.Length : DisplayText.Width(token.ToString());
                if (!verbatim && used > 0 && used + size > width)
                {
                    End(at);
                    Break(space ? token.ToString() : "");
                    used = 0;
                }
                if (!verbatim && space && used == 0) { start = i; continue; }
                if (size + used <= width) { used += size; continue; }
                while (at < i)
                {
                    int n = StringInfo.GetNextTextElementLength(text.AsSpan(at));
                    int cells = n == 1 && text[at] <= '~' ? 1 : DisplayText.GraphemeWidth(text.Substring(at, n));
                    if (used != 0 && used + cells > width) { End(at); Break(""); used = 0; }
                    if (cells > width) { End(at); row.Add(run with { Text = "?" }); start = at + n; cells = 1; }
                    used += cells;
                    at += n;
                }
            }
            End(text.Length);
        }
        rows.Add(row);
        return rows;
    }

    public static int ImageHeight(MarkdownImage image, int width, MarkdownOptions options)
    {
        double aspect = options.AspectRatio?.Invoke(image) ?? 1.6;
        if (options.Ascii || aspect == 0) return 1;
        if (!double.IsFinite(aspect) || aspect <= 0) aspect = 1.6;
        double cell = options.CellAspect is > 0 and < 128 ? options.CellAspect : 2;
        int limit = options.MaximumImageRows <= 0 ? 18 : Math.Min(128, options.MaximumImageRows);
        double shrink = options.ImageZoom is > 0 and < 1 ? options.ImageZoom : 1;
        return (int)Math.Clamp(Math.Ceiling(width * shrink / (aspect * cell)), 1, limit);
    }
}
