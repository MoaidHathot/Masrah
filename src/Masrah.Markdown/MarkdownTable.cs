namespace Masrah.Markdown;

public enum TextAlignment { Left, Center, Right }
public sealed record MarkdownCell(IReadOnlyList<MarkdownRun> Runs, IReadOnlyList<MarkdownImage>? Images = null,
    TextAlignment Alignment = TextAlignment.Left);
public sealed record MarkdownTableRow(bool Header, IReadOnlyList<MarkdownCell> Cells)
{
    public int SourceLine { get; init; }
    internal int JoinedLine { get; init; }
}

/// <summary>Table layout for both the Markdig reader and hosts with their own parsing pipeline.
/// Images and styled text participate in the same row and keep their own link targets.</summary>
public static class MarkdownTable
{
    public static IReadOnlyList<MarkdownRow> Layout(IReadOnlyList<MarkdownTableRow> rows, int columns, MarkdownOptions options)
    {
        int count = rows.Count == 0 ? 0 : rows.Max(r => r.Cells.Count);
        if (count == 0 || columns <= 0) return [];
        // Only pack a pure gallery of repeating caption/image pairs. Arbitrary data tables
        // must keep their columns. Keep each pair intact and preserve document order.
        double plate = (options.MaximumImageRows > 0 ? options.MaximumImageRows : 18) * options.CellAspect * 1.5;
        bool pairs = count == 2 && rows.Count % 2 == 0 && !options.Ascii &&
            rows.Select((r, i) => r.Cells.Count == count && r.Cells.All(cell => i % 2 == 0
                ? cell.Images is not { Count: > 0 } && cell.Runs.Any(run => !string.IsNullOrWhiteSpace(run.Text))
                : cell.Images is { Count: 1 } && cell.Runs.All(run => string.IsNullOrWhiteSpace(run.Text)))).All(ok => ok);
        if (pairs && rows.Count >= 4 && columns >= 4 * Math.Max(48, Math.Ceiling(plate)) + 9)
        {
            var gallery = new List<MarkdownTableRow>();
            for (int i = 0; i < rows.Count; i += 4)
            for (int j = i; j <= i + 1; j++)
                gallery.Add(j + 2 < rows.Count ? rows[j] with
                {
                    Cells = [.. rows[j].Cells, .. rows[j + 2].Cells], JoinedLine = rows[j + 2].SourceLine
                } : rows[j]);
            return Layout(gallery, columns, options);
        }
        var result = new List<MarkdownRow>();
        var t = options.Theme;
        var edge = Rgb.Lerp(t.Background, t.Muted, .48);
        var widths = new int[count];
        var media = new bool[count];
        foreach (var row in rows)
        for (int i = 0; i < row.Cells.Count; i++)
        {
            var cell = row.Cells[i];
            media[i] |= cell.Images?.Count > 0;
            widths[i] = Math.Max(widths[i], Math.Max(1, cell.Runs.Sum(r => DisplayText.Width(r.Text))));
        }
        // Spend spare columns on the media first. If the minimum won't fit, keep each label
        // with its value rather than shrinking six fields into vertical ribbons of letters.
        int budget = columns - 3 * (count - 1);
        int[] minimum = widths.Select((w, i) => media[i] ? 26 : Math.Min(w, 8)).ToArray();
        bool stacked = count > 1 && (minimum.Sum() > budget || pairs && options.ImageZoom > 1 && plate * 2 > budget);
        if (stacked && rows.Count % 2 == 0 && rows.Select((r, i) => r.Cells.Count == count &&
            r.Cells.All(cell => i % 2 == 0 ? cell.Images is not { Count: > 0 } : cell.Images is { Count: > 0 })).All(ok => ok))
        {
            // Screenshot galleries commonly alternate labels and pictures several times in
            // the same pipe table. Pair each picture with its own label before stacking.
            for (int i = 0; i < rows.Count; i += 2)
            for (int c = 0; c < count; c++)
                result.AddRange(Layout([rows[i] with { Cells = [rows[i].Cells[c]] }, rows[i + 1] with { Cells = [rows[i + 1].Cells[c]] }], columns, options));
            return result;
        }
        if (!stacked)
        {
            var desired = widths;
            widths = (int[])minimum.Clone();
            int left = budget - widths.Sum();
            while (left > 0)
            {
                int before = left;
                for (int i = 0; i < count && left > 0; i++)
                    if (media[i] || widths[i] < desired[i]) { widths[i]++; left--; }
                if (before == left) break;
            }
            if (count == 1) widths[0] = Math.Min(columns, widths[0]);
        }

        void Rule()
        {
            var row = new MarkdownRow { Width = columns };
            row.Add(new(new string(options.Ascii ? '-' : '─', stacked ? columns : widths.Sum() + 3 * (count - 1)), edge));
            result.Add(row);
        }
        var header = rows.FirstOrDefault(r => r.Header);
        int number = 0;
        foreach (var row in rows)
        {
            if (stacked && row.Header && rows.Any(r => !r.Header)) continue;
            int first = result.Count;
            if (stacked && number != 0) Rule();
            var cells = new List<List<MarkdownRow>>();
            for (int c = 0; c < count; c++)
            {
                var cell = c < row.Cells.Count ? row.Cells[c] : new MarkdownCell([]);
                int width = stacked ? columns : widths[c];
                var lines = new List<MarkdownRow>();
                if (stacked && !row.Header && header != null && c < header.Cells.Count)
                    lines.AddRange(Typesetting.Wrap(header.Cells[c].Runs.Select(r => r with { Style = r.Style | CellStyle.Bold }), width));
                if (cell.Runs.Count != 0)
                {
                    var runs = row.Header ? cell.Runs.Select(r => r with { Style = r.Style | CellStyle.Bold }) : cell.Runs;
                    lines.AddRange(Typesetting.Wrap(runs, width));
                }
                if (cell.Images != null)
                foreach (var image in cell.Images)
                {
                    int height = Typesetting.ImageHeight(image, width, options);
                    for (int y = 0; y < height; y++)
                        lines.Add(new MarkdownRow { Width = width, Images = [new(image, new Rect(0, -y, width, height))] });
                }
                cells.Add(lines);
                if (stacked) result.AddRange(lines);
            }
            if (!stacked)
            {
                int height = cells.Max(cell => cell.Count);
                for (int y = 0; y < height; y++)
                {
                    var line = new MarkdownRow { Width = columns, Background = row.Header || number % 2 == 0 ? t.Surface : null };
                    for (int i = 0; i < count; i++)
                    {
                        if (i > 0) line.Add(new(options.Ascii ? " | " : " │ ", edge));
                        var child = y < cells[i].Count ? cells[i][y] : null;
                        int start = line.Used;
                        if (i == 2 && row.JoinedLine > 0) line.JoinedSource = (start, row.JoinedLine);
                        if (child != null)
                        {
                            int space = widths[i] - child.Used;
                            var align = i < row.Cells.Count ? row.Cells[i].Alignment : TextAlignment.Left;
                            line.Pad(align == TextAlignment.Right ? space : align == TextAlignment.Center ? space / 2 : 0, t.Text);
                            foreach (var run in child.Runs) line.Add(run);
                            foreach (var placement in child.Media)
                                (line.Images ??= []).Add(placement with { Area = placement.Area with { X = start } });
                        }
                        line.Pad(start + widths[i] - line.Used, t.Text);
                    }
                    result.Add(line);
                }
                if (row.Header) Rule();
            }
            for (int i = first; i < result.Count; i++) result[i].SourceLine = row.SourceLine;
            number++;
        }
        return result;
    }
}
