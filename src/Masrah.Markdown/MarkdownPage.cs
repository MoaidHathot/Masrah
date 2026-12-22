using System.Net;
using System.Text.RegularExpressions;
using Markdig.Extensions.Alerts;
using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Mathematics;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Masrah.Markdown;

/// <summary>Measured document. Text is addressable in reading order independently of the viewport.</summary>
public sealed class MarkdownPage
{
    private readonly MarkdownOptions options;
    private readonly MarkdownDocument document;
    private readonly List<MarkdownRow> rows = [];
    private readonly Dictionary<string, int> anchors = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<int> headings = [];
    private readonly int prose, margin;
    private Theme T => options.Theme;
    public int Columns { get; }
    public int ReadingWidth => prose;
    public IReadOnlyList<MarkdownRow> Rows => rows;
    public IReadOnlyList<int> Headings => headings;
    public int FindAnchor(string id) => anchors.GetValueOrDefault(id.TrimStart('#'), -1);

    internal MarkdownPage(MarkdownDocument document, int columns, MarkdownOptions options, int? item = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
        this.options = options;
        this.document = document;
        Columns = columns;
        prose = options.ReadingWidth > 0 ? Math.Min(columns, options.ReadingWidth) : columns;
        margin = (columns - prose) / 2;
        if (item is int index) Block(document.Tree[index], 0);
        else foreach (var block in document.Tree) Block(block, 0);
        while (rows.Count > 0 && rows[^1].Width == 0) rows.RemoveAt(rows.Count - 1);
    }

    private void Gap()
    {
        if (rows.Count > 0 && rows[^1].Width != 0) rows.Add(new());
    }

    private void Block(Block block, int indent)
    {
        indent = Math.Clamp(indent, 0, prose - 1);
        int start = rows.Count;
        int x = margin + indent, width = prose - indent;
        switch (block)
        {
            case Markdig.Extensions.Yaml.YamlFrontMatterBlock: return;
            case ParagraphBlock marker when marker.Span.Length is 7 or 9 &&
                document.Source.AsSpan(marker.Span.Start, marker.Span.Length) is "[[_TOC_]]" or "[[TOC]]":
                Text([new("Contents", T.Text, CellStyle.Bold)], x, width);
                foreach (var heading in document.Tree.Descendants<HeadingBlock>())
                {
                    string? anchor = heading.GetAttributes().Id;
                    if (anchor == null) continue;
                    var links = Inlines(heading.Inline, T.Primary).Select(r => r with { Link = "#" + anchor });
                    Text(links, x, width, new string(' ', Math.Max(0, (heading.Level - 1) * 2)));
                }
                Gap();
                break;
            case HeadingBlock h:
                Gap();
                var title = Inlines(h.Inline, h.Level <= 2 ? T.Text : h.Level == 3 ? T.Primary : T.Secondary, CellStyle.Bold);
                var id = h.GetAttributes().Id;
                if (id != null) anchors.TryAdd(id, rows.Count);
                headings.Add(rows.Count);
                var lines = Text(title, x, width);
                lines[0].HeadingLevel = h.Level;
                lines[0].Anchor = id;
                if (h.Level == 1 && options.ScaledTitles && lines.Count == 1 && lines[0].Used * 2 <= width && title.All(r => r.Link == null))
                {
                    lines[0].Scaled = true;
                    rows.Add(new MarkdownRow { Offset = x, Width = width });
                }
                if (h.Level <= 2) Rule(x, width, h.Level == 1);
                Gap();
                break;
            case ThematicBreakBlock: Rule(x, width, false); Gap(); break;
            case Markdig.Extensions.Tables.Table table:
                foreach (var row in MarkdownTable.Layout(TableRows(table), width, options))
                {
                    row.Offset = x;
                    rows.Add(row);
                }
                Gap();
                break;
            case MathBlock math: Code("math", math.Lines.ToString(), x, width, math.Line + 2); break;
            case CodeBlock code:
                var language = code is FencedCodeBlock fence ? fence.Info ?? "" : "";
                Code(language, code.Lines.ToString(), x, width, code.Line + (code is FencedCodeBlock ? 2 : 1));
                break;
            case ListBlock list:
                int index = int.TryParse(list.OrderedStart, out int initial) ? initial : 1;
                foreach (var item in list.OfType<ListItemBlock>())
                {
                    string bullet = list.IsOrdered ? $"{index++}. " : options.Ascii ? "- " : indent == 0 ? "• " : "◦ ";
                    int first = rows.Count;
                    foreach (var child in item)
                    {
                        if (child is ParagraphBlock p)
                        {
                            var runs = Inlines(p.Inline, T.Text);
                            var task = p.Inline?.FirstChild is TaskList;
                            if (runs.Count != 0) Text(runs, x, width, task ? "" : first == rows.Count ? bullet : new string(' ', bullet.Length), T.Primary);
                            Images(p.Inline, x + bullet.Length, width - bullet.Length);
                        }
                        else Block(child, indent + bullet.Length);
                    }
                }
                Gap();
                break;
            case AlertBlock alert:
                var kind = alert.Kind.ToString().ToLowerInvariant();
                var ink = kind switch { "tip" => T.Success, "important" => T.Secondary, "warning" => T.Warning, "caution" => T.Danger, _ => T.Primary };
                Quote(alert, indent, ink, kind.Length == 0 ? "Note" : char.ToUpperInvariant(kind[0]) + kind[1..]);
                break;
            case QuoteBlock quote: Quote(quote, indent, T.Muted, null); break;
            case FootnoteGroup notes:
                Rule(x, width, false);
                foreach (var note in notes.OfType<Footnote>())
                {
                    anchors.TryAdd($"fn-{note.Order}", rows.Count);
                    foreach (var child in note)
                        if (child is ParagraphBlock p) Text(Inlines(p.Inline, T.Muted), x, width, $"[{note.Order}] ", T.Primary);
                        else Block(child, indent + 2);
                }
                break;
            case ContainerBlock container:
                foreach (var child in container) Block(child, indent);
                break;
            case HtmlBlock html:
                var raw = html.Lines.ToString();
                if (!raw.TrimStart().StartsWith("<!--", StringComparison.Ordinal))
                {
                    var plain = WebUtility.HtmlDecode(Regex.Replace(raw, "<[^>]*>", "", RegexOptions.NonBacktracking)).Trim();
                    if (plain.Length != 0) Text([new(plain, T.Text)], x, width);
                }
                break;
            case LeafBlock leaf when leaf.Inline != null:
                var body = Inlines(leaf.Inline, T.Text);
                if (body.Any(r => !string.IsNullOrWhiteSpace(r.Text))) Text(body, x, width);
                Images(leaf.Inline, x, width);
                Gap();
                break;
        }
        for (int i = start; i < rows.Count; i++) if (rows[i].SourceLine == 0) rows[i].SourceLine = block.Line + 1;
    }

    private void Quote(ContainerBlock quote, int indent, Rgb ink, string? title)
    {
        int x = margin + indent, width = prose - indent;
        var rail = options.Ascii ? "| " : "▌ ";
        if (title != null) Text([new(title, ink, CellStyle.Bold)], x, width, rail, ink, true);
        foreach (var child in quote)
        {
            if (child is ParagraphBlock p)
            {
                Text(Inlines(p.Inline, title == null ? T.Muted : T.Text), x, width, rail, ink, true);
                Images(p.Inline, x + 2, width - 2);
            }
            else Block(child, indent + 2);
        }
        Gap();
    }

    private void Rule(int x, int width, bool heavy)
    {
        var row = new MarkdownRow { Offset = x, Width = width };
        row.Add(new(new string(options.Ascii ? '-' : heavy ? '━' : '─', width), Rgb.Lerp(T.Background, T.Muted, heavy ? .65 : .4)));
        rows.Add(row);
    }

    private List<MarkdownRow> Text(IEnumerable<MarkdownRun> runs, int x, int width, string prefix = "", Rgb? ink = null, bool repeat = false, bool code = false)
    {
        if (DisplayText.Width(prefix) >= width) prefix = "";
        int padding = DisplayText.Width(prefix);
        var lines = Typesetting.Wrap(runs, width - padding, code);
        for (int i = 0; i < lines.Count; i++)
        {
            var row = lines[i];
            row.Offset = x;
            row.Width = width;
            if (prefix.Length > 0)
            {
                string label = i == 0 || repeat ? prefix : new string(' ', padding);
                row.Pieces.Insert(0, new(label, ink ?? T.Muted));
                row.Used += padding;
                row.Prefix = label.Length;
            }
            rows.Add(row);
        }
        return lines;
    }

    private void Code(string language, string code, int x, int width, int source)
    {
        code = code.TrimEnd('\n', '\r');
        if (options.Illustration?.Invoke(language, code) is { } illustration)
        {
            Image(illustration, x, width);
            Gap(); return;
        }
        string caption = string.IsNullOrWhiteSpace(language) ? "text" : DisplayText.Sanitize(language);
        var header = new MarkdownRow { Offset = x, Width = width, Background = Rgb.Lerp(T.Surface, T.Muted, .12), Code = code };
        const string copy = "  Copy ";
        header.Add(new(DisplayText.Prefix("  " + caption, width >= 16 ? width - copy.Length : width), T.Primary, CellStyle.Bold));
        if (width >= 16)
        {
            header.Pad(width - header.Used - copy.Length, T.Text);
            header.Add(new(copy, T.Muted));
        }
        rows.Add(header);
        var lines = code.ReplaceLineEndings("\n").Split('\n');
        int digits = Math.Max(2, lines.Length.ToString().Length);
        for (int i = 0; i < lines.Length; i++)
        {
            string raw = lines[i].Replace("\t", "    ");
            var diff = language == "diff" && raw.Length > 0 ? raw[0] : '\0';
            var sign = diff == '+' ? T.Success : diff == '-' ? T.Danger : T.Text;
            string gutter = options.LineNumbers && width > 12 ? $"{(i + 1).ToString().PadLeft(digits)}  " : " ";
            var runs = options.Highlight?.Invoke(language, raw) ?? [new MarkdownRun(raw, sign)];
            foreach (var line in Text(runs, x, width, gutter, code: true))
            {
                line.SourceLine = source + i;
                line.Background = diff is '+' or '-' ? Rgb.Lerp(T.Surface, sign, .14) : T.Surface;
            }
        }
        Gap();
    }

    private void Images(ContainerInline? inline, int x, int width)
    {
        if (width <= 0 || inline == null) return;
        var images = GetImages(inline).ToArray();
        if (images.Length == 1) Image(images[0], x, width);
        else if (images.Length > 1)
        {
            var cells = images.Select(p => new MarkdownCell([], [p])).ToArray();
            foreach (var row in MarkdownTable.Layout([new(false, cells)], width, options)) { row.Offset = x; rows.Add(row); }
        }
    }

    private void Image(MarkdownImage image, int x, int width)
    {
        if (options.Ascii || options.AspectRatio?.Invoke(image) == 0)
        {
            Text([new(image.Alt, T.Muted, CellStyle.Italic, Link: image.Link)], x, width);
            return;
        }
        int height = Typesetting.ImageHeight(image, width, options);
        for (int i = 0; i < height; i++)
            rows.Add(new MarkdownRow { Offset = x, Width = width, Images = [new(image, new Rect(0, -i, width, height))] });
    }

    private List<MarkdownTableRow> TableRows(Markdig.Extensions.Tables.Table table)
    {
        var result = new List<MarkdownTableRow>();
        foreach (var row in table.OfType<TableRow>())
        {
            var cells = new List<MarkdownCell>();
            foreach (var cell in row.OfType<TableCell>())
            {
                var runs = new List<MarkdownRun>();
                var media = new List<MarkdownImage>();
                foreach (var leaf in cell.Descendants<LeafBlock>())
                {
                    if (runs.Count > 0) runs.Add(new("\n", T.Text));
                    if (leaf.Inline is { } group) { runs.AddRange(Inlines(group, T.Text)); media.AddRange(GetImages(group)); }
                    else runs.Add(new(leaf.Lines.ToString(), T.Accent));
                }
                var align = table.ColumnDefinitions.ElementAtOrDefault(cells.Count)?.Alignment switch
                {
                    TableColumnAlign.Right => TextAlignment.Right,
                    TableColumnAlign.Center => TextAlignment.Center,
                    _ => TextAlignment.Left
                };
                cells.Add(new(runs, media, align));
                for (int i = 1; i < cell.ColumnSpan; i++) cells.Add(new([]));
            }
            result.Add(new(row.IsHeader, cells) { SourceLine = row.Line + 1 });
        }
        return result;
    }

    private static IEnumerable<MarkdownImage> GetImages(ContainerInline root)
    {
        foreach (var image in root.Descendants<LinkInline>().Where(link => link.IsImage))
        {
            string? target = null;
            for (var parent = image.Parent; parent != null; parent = parent.Parent)
                if (parent is LinkInline { IsImage: false } link) { target = link.Url; break; }
            var alt = string.Concat(image.Descendants<LiteralInline>().Select(child => child.Content.ToString()));
            yield return new(image.Url ?? "", string.IsNullOrWhiteSpace(alt) ? "Image" : alt, target);
        }
    }

    private List<MarkdownRun> Inlines(ContainerInline? inline, Rgb ink, CellStyle style = CellStyle.None)
    {
        var runs = new List<MarkdownRun>();
        if (inline != null) Walk(inline, new("", ink, style));
        return runs;

        void Walk(ContainerInline group, MarkdownRun r)
        {
            foreach (var child in group)
            {
                switch (child)
                {
                    case LiteralInline l: runs.Add(r with { Text = l.Content.ToString() }); break;
                    case Markdig.Extensions.Abbreviations.AbbreviationInline abbreviation:
                        runs.Add(r with { Text = abbreviation.Abbreviation.Label ?? "", Style = r.Style | CellStyle.Underline }); break;
                    case LineBreakInline b: runs.Add(r with { Text = b.IsHard ? "\n" : " " }); break;
                    case HtmlEntityInline e: runs.Add(r with { Text = e.Transcoded.ToString() }); break;
                    case HtmlInline tag when tag.Tag.StartsWith("<br", StringComparison.OrdinalIgnoreCase): runs.Add(r with { Text = "\n" }); break;
                    case TaskList task:
                        runs.Add(r with { Text = options.Ascii ? task.Checked ? "[x]" : "[ ]" : task.Checked ? "☑" : "☐", Ink = task.Checked ? T.Success : T.Muted }); break;
                    case FootnoteLink f when !f.IsBackLink:
                        int n = f.Footnote?.Order ?? f.Index + 1;
                        runs.Add(new($"[{n}]", T.Primary, Link: $"#fn-{n}")); break;
                    case CodeInline code: runs.Add(r with { Text = code.Content, Ink = T.Accent, Background = T.Surface }); break;
                    case MathInline math: runs.Add(r with { Text = math.Content.ToString(), Ink = T.Secondary, Style = r.Style | CellStyle.Italic }); break;
                    case AutolinkInline link: runs.Add(new(link.Url, T.Primary, r.Style | CellStyle.Underline, Link: link.IsEmail ? "mailto:" + link.Url : link.Url)); break;
                    case LinkInline link:
                        if (!link.IsImage) Walk(link, r with { Ink = T.Primary, Link = link.Url, Style = r.Style | CellStyle.Underline });
                        break;
                    case EmphasisInline e:
                        var flags = e.DelimiterChar switch
                        {
                            '~' when e.DelimiterCount > 1 => CellStyle.Strikethrough,
                            '+' => CellStyle.Underline, '=' => CellStyle.Reverse,
                            _ => e.DelimiterCount > 1 ? CellStyle.Bold : CellStyle.Italic
                        };
                        Walk(e, r with { Style = r.Style | flags }); break;
                    case ContainerInline nested: Walk(nested, r); break;
                }
            }
        }
    }
}
