using System.Globalization;
using System.Numerics;

namespace Masrah.Examples;

public sealed partial class Patchwork
{
    partial void DescribeDesk(Frame frame);
    partial void DescribeRevision(Frame frame, Revision revision, Rect row, int index, bool selected, bool done);
    partial void DescribeFile(Frame frame, ChangedFile change, Rect row, int index);
    partial void DescribeButton(Frame frame, Rect chip, string focus, int index);
    private static readonly Rgb Base = Rgb.Hex(0x080e1b), Slate = Rgb.Hex(0x101b30), Inset = Rgb.Hex(0x162541),
        Line = Rgb.Hex(0x314664), White = Rgb.Hex(0xeaf2ff), Muted = Rgb.Hex(0x91a6c4),
        Mint = Rgb.Hex(0x54efc2), Blue = Rgb.Hex(0x68cffa), Violet = Rgb.Hex(0xbd9bff),
        Gold = Rgb.Hex(0xffcc72), Pink = Rgb.Hex(0xff799c), Added = Rgb.Hex(0x103633), Deleted = Rgb.Hex(0x401e32);
    private static readonly Theme Title = Themes.Aurora with { Primary = Mint, Secondary = Blue, Accent = Violet };
    private readonly CachedArtwork logo = new(12, 5, (s, _) =>
    {
        s.Clear(Base.ToVector());
        var pen = new Sketch(s);
        for (var i = 2; i >= 0; i--)
        {
            var center = new Vector2(12, 6 + i * 4);
            var color = i switch { 0 => Mint, 1 => Blue, _ => Violet };
            pen.Polygon([center - new Vector2(11, 0), center - new Vector2(0, 6), center + new Vector2(11, 0), center + new Vector2(0, 6)], color);
            pen.Polygon([center - new Vector2(11, 0), center - new Vector2(0, 6), center + new Vector2(11, 0), center + new Vector2(0, 3)], color.Scale(.62));
        }
    });
    private static string Day(DateOnly date) => date.ToString("dd MMM", CultureInfo.InvariantCulture);
    private static string Short(string text, int width) => DisplayText.Truncate(text, Math.Max(0, width));
    private static int Reveal(int index, int first, int count, int height) => Math.Min(Math.Max(0, count - height), Math.Clamp(first, Math.Max(0, index + 1 - height), index));

    private void Masthead(Frame f, int height)
    {
        var c = f.Canvas;
        if (height >= 7 && !c.Ascii)
        {
            f.Widget(logo, new(1, 0, 12, 5));
            PixelFont.Draw(c, 15, 0, "PATCHWORK", Title, 0, shadow: false);
            c.Text(15, 4, "C O D E   R E V I E W    /    " + (source is SampleRepository ? "SAMPLE PROJECT" : "LOCAL HISTORY"), Muted);
        }
        else c.Text(1, 0, " PATCHWORK   /   CODE REVIEW ", Base, CellStyle.Bold, background: Mint);
        if (height >= 7)
        {
            var start = c.Width - 36;
            c.Text(start, 0, "ACTIVITY    /    LAST 28 DAYS", Muted, CellStyle.Bold);
            var days = new int[28];
            var end = source is SampleRepository ? history.Commits[0].Date : DateOnly.FromDateTime(DateTime.Today);
            foreach (var r in history.Commits)
            {
                var n = end.DayNumber - r.Date.DayNumber;
                if ((uint)n < 28) days[27 - n]++;
            }
            var highest = Math.Max(1, days.Max());
            for (var i = 0; i < days.Length; i++)
            {
                var count = days[i];
                var x = start + i + i / 7 * 2;
                var intensity = (double)count / highest;
                var tone = Rgb.Lerp(Blue, Mint, intensity);
                for (var y = 0; y < 3; y++)
                {
                    var color = Rgb.Lerp(Inset, tone, Math.Clamp(intensity * 3 - y, 0, 1));
                    c.Set(x, 4 - y, c.Ascii ? intensity * 3 > y ? '#' : '.' : '▆', color);
                }
            }
        }
        var ribbon = f.Bounds.Row(height - 2);
        c.Fill(ribbon, Inset);
        var completed = history.Commits.Count(r => reviewed.Contains(r.Id));
        var progress = $" {completed}/{history.Commits.Length} reviewed ";
        var right = c.Width - progress.Length - 1;
        var name = $"  {history.Name}   /   {history.Branch} ";
        f.Text(ribbon.SplitLeft(right).Left, Short(name, right), Blue, CellStyle.Bold);
        c.Text(right, ribbon.Y, progress, Base, CellStyle.Bold, background: Mint);
        if (right > 70)
        {
            var at = right - 17;
            c.HorizontalLine(at, ribbon.Y, 15, Line, '-');
            c.HorizontalLine(at, ribbon.Y, 15 * completed / Math.Max(1, history.Commits.Length), Mint, c.Ascii ? '=' : '━');
        }
    }

    private Rect Card(Frame f, Rect box, string id, string title, Rgb accent)
    {
        var focused = pane == id;
        f.Canvas.Box(box, focused ? accent : Line, Slate);
        f.Text(box.Row(0).Inset(2, 0), " " + title + " ", focused ? Base : accent, CellStyle.Bold);
        if (focused) f.Canvas.Text(box.X + 2, box.Y, " " + title + " ", Base, CellStyle.Bold, box.Width - 4, accent);
        return box.Inset(1, 1);
    }
    private void DrawHistory(Frame f, Rect box)
    {
        var c = f.Canvas;
        var area = Card(f, box, Commits, $"1  HISTORY   {visible.Count}", Mint);
        var prompt = area.Row(0).Inset(1, 0);
        var filters = (onlyPins ? "  PINNED" : "") + (pendingOnly ? "  PENDING" : "");
        c.Fill(prompt, Base);
        f.Text(prompt, " / " + (query.Length == 0 && filters.Length == 0 ? "Search message, SHA, author" : query + filters), query.Length == 0 ? Muted : Gold);
        c.Register(prompt, Commits, ActionBase);
        var body = area.Below(2);
        var step = body.Height >= 22 ? 3 : 2;
        historyPage = Math.Max(1, body.Height / step);
        historyTop = Reveal(selection, historyTop, visible.Count, historyPage);
        for (var i = historyTop; i < Math.Min(visible.Count, historyTop + historyPage); i++)
        {
            var r = visible[i];
            var item = body.Row((i - historyTop) * step, step);
            var current = i == selection;
            var pin = pins.Contains(r.Id);
            var done = reviewed.Contains(r.Id);
            var color = done ? Mint : pin ? Gold : r.Title.StartsWith("fix", StringComparison.OrdinalIgnoreCase) ? Pink : r.Title.StartsWith("feat", StringComparison.OrdinalIgnoreCase) ? Blue : Violet;
            var paper = current ? Rgb.Hex(0x223d58) : item.Contains(f.Input.MouseX, f.Input.MouseY) ? Inset : Slate;
            c.Fill(item, paper);
            c.Register(item, Commits, i);
            c.Register(new Rect(item.X, item.Y, 1, 1), Commits, ReviewBase + i);
            DescribeRevision(f, r, item, i, current, done);
            c.Set(item.X, item.Y, current ? '>' : done ? '*' : c.Ascii ? 'o' : '●', color);
            c.Set(item.X, item.Y + 1, c.Ascii ? '|' : '│', current ? Mint : Line);
            var text = item.SplitLeft(2).Right;
            f.Text(text.Row(0), Short(r.Title, text.Width - 1), current ? Mint : White, CellStyle.Bold);
            c.Text(text.X, text.Y + 1, r.Id[..8], color);
            c.Text(text.X + 10, text.Y + 1, Short(r.Author, text.Width - 21), Muted);
            c.Text(text.Right - 8, text.Y + 1, Day(r.Date), Muted);
            if (pin) c.Set(text.Right - 10, text.Y + 1, '*', Gold);
            if (done) c.Set(text.X + 8, text.Y + 1, c.Ascii ? '+' : '✓', Mint);
            if (notes.ContainsKey(r.Id)) c.Set(text.Right - 1, text.Y + 1, '!', Violet);
        }
        if (visible.Count == 0) f.Text(body, " No matches. Backspace clears filters.", Gold);
    }

    private void DrawFiles(Frame f, Rect box)
    {
        var c = f.Canvas;
        var plus = files.Sum(x => (long)x.Added);
        var minus = files.Sum(x => (long)x.Removed);
        var area = Card(f, box, Files, $"2  CHANGES   {files.Length} files", Blue).Inset(1, 0);
        if (Current is not { } r) return;
        f.Text(area.Row(0), Short(r.Title, area.Width), White, CellStyle.Bold);
        var count = $"+{plus}  -{minus}";
        f.Text(area.Row(1), Short($"{r.Id[..8]}   {r.Author}   {Day(r.Date)}", area.Width - count.Length - 2), Muted);
        c.Text(area.Right - count.Length, area.Y + 1, count, Mint, CellStyle.Bold);
        var hasNote = notes.TryGetValue(r.Id, out var note);
        if (hasNote) f.Text(area.Row(2), "NOTE   " + note, Gold);
        var body = area.Below(hasNote ? 4 : 3);
        filesPage = Math.Max(1, body.Height);
        filesTop = Reveal(file, filesTop, files.Length, filesPage);
        for (var i = filesTop; i < Math.Min(files.Length, filesTop + filesPage); i++)
        {
            var change = files[i];
            var rect = body.Row(i - filesTop);
            if (i == file) c.Fill(rect, Rgb.Hex(0x203856));
            c.Register(rect, Files, i);
            DescribeFile(f, change, rect, i);
            var marker = change.Binary ? '#' : change.Added == 0 ? '-' : change.Removed == 0 ? '+' : '~';
            c.Set(rect.X, rect.Y, marker, marker == '+' ? Mint : marker == '-' ? Pink : Blue);
            var suffix = change.Binary ? "binary" : $"+{change.Added} -{change.Removed}";
            var meter = rect.Width >= 48 ? 12 : 0;
            var width = rect.Width - 4 - suffix.Length - meter;
            c.Text(rect.X + 2, rect.Y, Short(DisplayText.Sanitize(change.Path), width), i == file ? White : Muted);
            c.Text(rect.Right - suffix.Length - meter, rect.Y, suffix, change.Binary ? Muted : White);
            if (meter == 0 || change.Binary) continue;
            var add = (int)Math.Round(10d * change.Added / Math.Max(1L, (long)change.Added + change.Removed));
            for (var j = 0; j < 10; j++) c.Set(rect.Right - 10 + j, rect.Y, c.Ascii ? j < add ? '+' : '-' : '▰', j < add ? Mint : Pink);
        }
        if (files.Length == 0) f.Text(body, changes.IsRunning ? "Reading changes..." : changes.Error?.Message ?? initialError ?? "Empty commit", Muted);
    }

    private void DrawPatch(Frame f, Rect box)
    {
        var c = f.Canvas;
        var area = Card(f, box, Diff, "3  UNIFIED PATCH", Violet);
        if (CurrentFile is not { } change) return;
        var label = Short(DisplayText.Sanitize(change.Path), area.Width - 16);
        f.Text(area.Row(0), "  " + label, Blue, CellStyle.Bold);
        if (change.Binary || lines.Length == 0)
        {
            f.Text(area.Row(2), change.Binary ? "  Binary file. No textual patch." : patch.IsRunning ? "  Loading patch..." : patch.Error?.Message ?? initialError ?? "  No text changes.", Muted);
            return;
        }
        var body = area.Below(2);
        linePage = Math.Max(1, body.Height);
        scroll = Math.Clamp(scroll, 0, lines.Length - 1);
        c.Text(area.Right - 13, area.Y, $"{scroll + 1}/{lines.Length}", Muted, maxWidth: 13);
        c.Register(body, Diff);
        for (var i = scroll; i < Math.Min(lines.Length, scroll + body.Height); i++)
        {
            var line = lines[i]; var row = body.Row(i - scroll);
            var (ink, paper) = line.Kind switch { '+' => (Mint, Added), '-' => (Pink, Deleted), '@' => (Violet, Inset), _ => (White, Slate) };
            c.Fill(row, paper);
            if (line.Kind == '@') { f.Text(row, "  " + line.Text, ink); continue; }
            var wide = row.Width >= 48;
            var start = wide ? 14 : 8;
            if (wide && line.Old > 0) c.Text(row.X, row.Y, $"{line.Old,5}", Muted, maxWidth: 5);
            if (line.New > 0) c.Text(row.X + (wide ? 6 : 0), row.Y, $"{line.New,5}", Muted, maxWidth: 5);
            c.Set(row.X + start - 2, row.Y, line.Kind, ink);
            var text = line.Text;
            if (horizontal > 0)
            {
                var startIndex = Math.Min(text.Length, horizontal);
                if (startIndex < text.Length && char.IsLowSurrogate(text[startIndex])) startIndex++;
                text = text[startIndex..];
            }
            c.Text(row.X + start, row.Y, text, ink, maxWidth: row.Width - start - 1);
            if (lineQuery.Length > 0 && text.IndexOf(lineQuery, StringComparison.OrdinalIgnoreCase) is var match && match >= 0)
            {
                var offset = DisplayText.Width(text[..match]);
                if (offset < row.Width - start - 1) c.Text(row.X + start + offset, row.Y, text.Substring(match, lineQuery.Length), Base, CellStyle.Bold, row.Width - start - offset - 1, Gold);
            }
        }
    }
    private void Sheet(Frame f)
    {
        var help = editing == Edit.Help;
        var picking = editing is Edit.FindFile or Edit.FindLine;
        var box = f.Bounds.Center(70, help ? 18 : picking ? 14 : 8);
        f.Canvas.Dim(f.Bounds, .74);
        var title = editing switch { Edit.Note => "ANNOTATE", Edit.Report => "EXPORT MARKDOWN", Edit.Search => "SEARCH HISTORY", Edit.FindLine => "FIND IN PATCH", Edit.FindFile => "JUMP TO FILE", _ => "KEYBOARD GUIDE" };
        var body = f.Panel(box, "  " + title + "  ", true);
        if (help)
        {
            string[] rows = ["1 / 2 / 3        History, files, patch", "Tab / Shift+Tab  Cycle panes     H / L  move left / right",
                "J / K            Next / previous row     PgUp / PgDn  page", "Enter            Drill into selection / expand patch", "N / Shift+N      Next / previous hunk    Z  focus patch",
                "Left / Right     Scroll long lines in a patch", "/                Search by author, message or hash",
                "F file finder    Ctrl+F find in patch    [ / ] previous / next",
                "Space / V        Mark reviewed          U  pending only", "B                Pin commit             P  pinned only",
                "A                Annotate               E  export Markdown", "Backspace        Clear filters           R  refresh history",
                "F3               Search commands        Q  quit", "", "Review state is in memory. Export before quitting."];
            for (var i = 0; i < rows.Length; i++) f.Text(body.Row(i), rows[i], i % 2 == 0 ? Mint : White);
            return;
        }
        f.Text(body, editing switch { Edit.Search => $"{visible.Count} matching commits  /  space separates terms", Edit.Note => "Add a session note. Clear the field to remove it.", Edit.FindFile or Edit.FindLine => $"{hits.Count} matches    Up/down select", _ => "Choose a new .md file. Existing files are never overwritten." }, Muted);
        var input = body.Row(2);
        f.Canvas.Fill(input, field.SelectionLength > 0 ? Mint : Base);
        var first = field.FirstVisible(input.Width);
        f.Text(input, field.Text[first..], field.SelectionLength > 0 ? Base : White);
        if (field.SelectionLength == 0) f.Canvas.SetBackground(input.X + DisplayText.Width(field.Text[first..field.Cursor]), input.Y, Mint);
        if (picking)
        {
            var firstMatch = Math.Max(0, picked - 5);
            for (var i = firstMatch; i < Math.Min(hits.Count, firstMatch + 6); i++)
            {
                var item = hits[i];
                var text = editing == Edit.FindFile ? DisplayText.Sanitize(files[item].Path) : $"{item + 1,4}   {lines[item].Text.Trim()}";
                var r = body.Row(4 + i - firstMatch);
                if (i == picked) f.Canvas.Fill(r, Blue);
                f.Text(r, Short(text, r.Width), i == picked ? Base : White);
            }
        }
        f.Text(body.Row(picking ? 10 : 4), "Enter accept     Esc cancel     Ctrl+A select all", Blue);
    }
    public override void Draw(Frame f)
    {
        var c = f.Canvas;
        c.Fill(f.Bounds, Base);
        if (c.Width < 38 || c.Height < 15) { f.Text(f.Bounds, "PATCHWORK / resize to 38 x 15", Mint); return; }
        f.UseCommands(commands);
        if (focusAfter is { } focusTarget) { f.Input.Focus(focusTarget); focusAfter = null; }
        // A key batch can both move the selection and open a picker. Its hits
        // must index the new rows, not the previous selection's file or patch.
        var priorFiles = files;
        var priorLines = lines;
        Load(f);
        if ((editing == Edit.FindFile && priorFiles != files) || (editing == Edit.FindLine && priorLines != lines)) MatchItems();
        var head = c.Width >= 111 && c.Height >= 32 ? 7 : 3;
        Masthead(f, head);
        var work = f.Bounds.Row(head, c.Height - head - 3).Inset(1, 0);
        var narrow = c.Width < 90 || work.Height < 17;
        var (historyArea, details) = work.SplitLeft(Math.Clamp(work.Width * 38 / 100, 35, 58), 1);
        var fileArea = details.Row(0, Math.Clamp(details.Height * 37 / 100, 8, 14));
        var diffArea = details.Below(fileArea.Height);
        if (expanded && pane != Diff) expanded = false;
        if (narrow || expanded)
        {
            historyArea = pane == Commits ? work : default;
            fileArea = pane == Files ? work : default;
            diffArea = pane == Diff ? work : default;
        }
        var focus = pane;
        if (!CapturesInput || focus == Commits) f.Input.Register(Commits, historyArea, this);
        if (!CapturesInput || focus == Files) f.Input.Register(Files, fileArea, this);
        if (!CapturesInput || focus == Diff) f.Input.Register(Diff, diffArea, this);
        DescribeDesk(f);
        if (!historyArea.IsEmpty) DrawHistory(f, historyArea);
        if (!fileArea.IsEmpty) DrawFiles(f, fileArea);
        if (!diffArea.IsEmpty) DrawPatch(f, diffArea);
        f.Text(f.Bounds.Row(c.Height - 3).Inset(2, 0), Short(refresh.IsRunning ? "Refreshing..." : refresh.Error?.Message ?? status, c.Width - 4), Gold);
        var x = 1;
        string[] keys = ["/ Search", "V Review", "B Pin", "A Note", "Z Zoom", "U Pending", "P Pins", "E Export", "R Reload", "? Help", "F3 Menu"];
        for (var i = 0; i < keys.Length; i++)
        {
            var key = keys[i];
            if (x + key.Length + 2 >= c.Width) break;
            var chip = new Rect(x, c.Height - 2, key.Length + 2, 1);
            var active = i == 5 && pendingOnly || i == 6 && onlyPins || i == 4 && expanded || chip.Contains(f.Input.MouseX, f.Input.MouseY);
            c.Fill(chip, active ? Mint : Inset);
            c.Text(x + 1, chip.Y, key, active ? Base : commands.Commands[i].CanExecute ? White : Muted, CellStyle.Bold);
            c.Register(chip, focus, ActionBase + i);
            DescribeButton(f, chip, focus, i);
            x = chip.Right + 1;
        }
        f.Text(f.Bounds.Row(c.Height - 1).Inset(1, 0), "1 History   2 Files   3 Patch   J/K move   F file   Ctrl+F find   N next hunk   Tab cycle   ? Help   Q quit", Muted);
        if (CapturesInput) Sheet(f);
        f.Center(palette);
    }
}
