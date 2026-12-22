using System.Globalization;
using Masrah.Globalization;

namespace Masrah.Documents;

public enum DiffKind { Equal, Added, Removed, Modified }
public readonly record struct DiffRow(int Left, int Right, string Before, string After, DiffKind Kind);

/// <summary>Patience anchors with bounded exact LCS in each gap. Large all-different gaps
/// fall back to a replacement hunk instead of allocating a quadratic table.</summary>
public static class Diff
{
    public static IReadOnlyList<DiffRow> Compare(string before, string after)
    {
        var a = before.ReplaceLineEndings("\n").Split('\n');
        var b = after.ReplaceLineEndings("\n").Split('\n');
        var result = new List<DiffRow>();
        int left = 0, right = 0;
        void Gap(int x, int y)
        {
            while (left < x || right < y)
            {
                bool l = left < x, r = right < y;
                result.Add(new(l ? left + 1 : 0, r ? right + 1 : 0, l ? a[left++] : "", r ? b[right++] : "",
                    !l ? DiffKind.Added : !r ? DiffKind.Removed : DiffKind.Modified));
            }
        }
        void Equal(int x, int y)
        {
            Gap(x, y);
            result.Add(new(x + 1, y + 1, a[x], b[y], DiffKind.Equal)); left = x + 1; right = y + 1;
        }
        void Hunk(int x, int y)
        {
            while (left < x && right < y && a[left] == b[right]) Equal(left, right);
            int tail = 0;
            while (x > left && y > right && a[x - 1] == b[y - 1]) { x--; y--; tail++; }
            int len = x - left, other = y - right;
            if (len > 0 && other > 0 && (long)len * other <= 262144)
            {
                int l = left, r = right;
                var score = new int[len + 1, other + 1];
                for (int i = len - 1; i >= 0; i--)
                for (int j = other - 1; j >= 0; j--)
                    score[i, j] = a[i + l] == b[j + r] ? 1 + score[i + 1, j + 1] : Math.Max(score[i + 1, j], score[i, j + 1]);
                for (int i = 0, j = 0; i < len && j < other;)
                    if (a[i + l] == b[j + r]) Equal(l + i++, r + j++);
                    else if (score[i + 1, j] >= score[i, j + 1]) i++; else j++;
            }
            Gap(x, y);
            for (int i = 0; i < tail; i++) Equal(left, right);
        }
        static Dictionary<string, int> Unique(string[] lines)
        {
            var unique = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < lines.Length; i++) if (!unique.TryAdd(lines[i], i)) unique[lines[i]] = -1;
            return unique;
        }
        var first = Unique(a); var second = Unique(b);
        var ends = new List<int>(); var positions = new List<int>(); var prev = new int[a.Length];
        for (int i = 0; i < a.Length; i++)
        {
            if (first[a[i]] < 0 || !second.TryGetValue(a[i], out int j) || j < 0) continue;
            int k = ~ends.BinarySearch(j);
            prev[i] = k == 0 ? -1 : positions[k - 1];
            if (k == ends.Count) { ends.Add(j); positions.Add(i); }
            else { ends[k] = j; positions[k] = i; }
        }
        var anchors = new Stack<int>();
        for (int i = positions.Count == 0 ? -1 : positions[^1]; i >= 0; i = prev[i]) anchors.Push(i);
        foreach (var i in anchors) { int j = second[a[i]]; Hunk(i, j); Equal(i, j); }
        Hunk(a.Length, b.Length);
        return result;
    }
    public static (int Start, int Length) ChangedRange(string line, string other)
    {
        int shared = Math.Min(line.Length, other.Length), first = 0, last = 0;
        while (first < shared && line[first] == other[first]) first++;
        while (last < shared - first && line[^(last + 1)] == other[^(last + 1)]) last++;
        var stops = StringInfo.ParseCombiningCharacters(line);
        int start = Array.BinarySearch(stops, first), end = Array.BinarySearch(stops, line.Length - last);
        int left = first == line.Length || start >= 0 ? first : stops[~start - 1];
        int right = end >= 0 ? line.Length - last : ~end >= stops.Length ? line.Length : stops[~end];
        return (left, right - left);
    }
}

public sealed class DiffView : Control
{
    private readonly VirtualFlow<int> flow;
    private readonly List<DiffRow> unified = [];
    private readonly ResourceCache<(int, bool), TextLayout> cache = new(new(4 << 20));
    private bool split;
    private Theme? theme;
    private int width;
    public IReadOnlyList<DiffRow> Rows { get; }
    public bool SideBySide { get; set; } = true;
    public override int Width => 110;
    public override int Height => 22;
    private IReadOnlyList<DiffRow> Active => split ? Rows : unified;
    public DiffView(string id, string before, string after) : base(id)
    {
        Rows = Diff.Compare(before, after);
        foreach (var row in Rows)
        {
            if (row.Kind != DiffKind.Modified) unified.Add(row);
            else
            {
                unified.Add(row with { Kind = DiffKind.Removed, Right = 0, After = "" });
                unified.Add(row with { Kind = DiffKind.Added, Left = 0, Before = "" });
            }
        }
        flow = new(unified.Count, i => i, (i, _) => split ? Math.Max(Layout(i, false).Height, Layout(i, true).Height) : Layout(i, Active[i].Left == 0).Height);
    }
    private TextLayout Layout(int i, bool right)
    {
        if (cache.TryGet((i, right), out var layout)) return layout;
        var row = Active[i]; var text = right ? row.After : row.Before;
        layout = new TextLayout([new LayoutSpan(text, theme!.Text)], width, TextWrapping.Code);
        cache.Put((i, right), layout, 128 + text.Length * 96L);
        return layout;
    }
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (input is MouseInput { IsWheel: true } mouse) { flow.Scroll(mouse); return true; }
        if (input is not KeyInput key) return false;
        switch (key.Key)
        {
            case ConsoleKey.Spacebar: SideBySide = !SideBySide; break;
            case ConsoleKey.PageDown: flow.ScrollBy(flow.Height - 1); break;
            case ConsoleKey.PageUp: flow.ScrollBy(1 - flow.Height); break;
            case ConsoleKey.DownArrow: flow.ScrollBy(1); break;
            case ConsoleKey.UpArrow: flow.ScrollBy(-1); break;
            case ConsoleKey.Home: flow.ScrollTo(0); break;
            case ConsoleKey.End: flow.ScrollToItem(flow.Count - 1); break;
            case ConsoleKey.N or ConsoleKey.P:
                int step = key.Key == ConsoleKey.N ? 1 : -1;
                for (int i = flow.Capture().Index + step; (uint)i < flow.Count; i += step)
                    if (Active[i].Kind != DiffKind.Equal) { flow.ScrollToItem(i); break; }
                break;
            default: return false;
        }
        return true;
    }
    public override void Draw(Frame frame, Rect area)
    {
        if (area.Width < 10 || area.Height < 2) return;
        Register(frame, area); frame.Input.Describe(Id, "Document", "Comparison");
        var t = Palette ?? frame.Theme;
        bool mode = SideBySide && area.Width >= 48;
        int w = (mode ? (area.Width - 1) / 2 : area.Width) - 8;
        if (mode != split || theme != t || width != w)
        {
            var at = Active[flow.Capture().Index];
            bool switched = mode != split;
            theme = t; split = mode; width = w; cache.Clear();
            if (switched)
            {
                flow.Reset(Active.Count);
                for (int i = 0; i < Active.Count; i++)
                    if (at.Left != 0 && Active[i].Left == at.Left || at.Right != 0 && Active[i].Right == at.Right) { flow.ScrollToItem(i); break; }
            }
            else flow.Remeasure();
        }
        frame.Canvas.Fill(area, t.Background);
        frame.Text(area, split ? "  BEFORE" : "  CHANGES   Space split", t.Primary, CellStyle.Bold);
        if (split) frame.Text(area.SplitLeft(w + 8, 1).Right, "  AFTER", t.Secondary, CellStyle.Bold);
        flow.Draw(frame, area.Below(1), (f, r, i) =>
        {
            var row = Active[i];
            void DrawSide(Rect part, bool right)
            {
                int number = right ? row.Right : row.Left;
                if (number == 0) return;
                bool changed = row.Kind != DiffKind.Equal;
                var color = !changed ? t.Muted : right ? t.Success : t.Danger;
                if (changed) f.Canvas.Fill(part, Rgb.Lerp(t.Background, color, .12));
                f.Text(part, $"{number,5} {(!changed ? ' ' : right ? '+' : '-')}", color);
                var layout = Layout(i, right);
                var range = row.Kind == DiffKind.Modified ? Diff.ChangedRange(layout.Text, right ? row.Before : row.After) : default;
                layout.Draw(f.Canvas, part.SplitLeft(8).Right, marks: [new(range.Start, range.Length, Rgb.Lerp(t.Background, color, .45))]);
            }
            if (!split) DrawSide(r, row.Left == 0);
            else
            {
                var (left, right) = r.SplitLeft(w + 8, 1);
                DrawSide(left, false); DrawSide(right, true);
                f.Canvas.Fill(left.Right, r.Y, 1, r.Height, t.Background, f.Canvas.Ascii ? '|' : '│', t.Muted);
            }
        });
    }
}
