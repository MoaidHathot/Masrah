using Masrah.Documents;
using Masrah.Globalization;
using Masrah.Markdown;

namespace Masrah.Playground;

/// <summary>One real control per tab. The notebook callback counts data, it never evaluates source.</summary>
public sealed class FieldDesk : Scene
{
    private const string Guide = """
        # Elliott Bay · Observation log

        All instruments are local. **Page Down** explores the archive. Select a sample to update its status.

        ```instrument
        Water quality
        ```

        ## Survey route

        | Station | Temp °C | Visibility | Status |
        | --- | ---: | ---: | --- |
        | Pier 62 | 12.4 | 14 m | Clear |
        | Harbor Island | 11.8 | 9 m | Cloudy |
        | Alki | 12.1 | 12 m | Clear |

        > Three cultures, one shoreline · Seattle · سياتل · シアトル

        Use **F4** to compare revisions, **F5** for a streaming log or **F6** for a notebook.
        """;
    private static readonly string[] Tabs = ["Logbook", "Compare", "Messages", "Notebook", "Source"];
    private readonly VirtualDocument guide;
    private readonly ChatView chat = new("radio");
    private readonly Notebook book = new("book");
    private readonly DiffView diff;
    private readonly CodeEditor editor = new("source", Guide) { Minimap = true };
    private readonly CommandMap commands;
    private readonly int cell, signal;
    private int tab, samples, chars;
    private const string Message = "The new temperature is **12.4 °C**. Visibility is improving.\n\nNext stop: `Alki` at 16:30.";
    public FieldDesk()
    {
        var components = new ComponentRegistry().Register("instrument", context =>
            Button.Create("sample", "Collect sample · " + context.Body.Trim()).OnClick(() => samples++));
        var archive = string.Concat(Enumerable.Range(1, 10_000).Select(i => $"\n\nRecord {i:00000}   ·   Depth {i % 57 + 3} m   ·   Current {i % 7} kn"));
        guide = new("logbook", new MarkdownDocument(Guide + archive), components);
        diff = new("compare", Guide.Replace("12.4", "12.1").Replace("Cloudy", "Clear"), Guide);
        chat.Append(Speaker.User, "What changed at **Pier 62**?");
        chat.ToolResult("buoy 17", "Readings: `12.1 → 12.4` · *recorded 16:15*");
        signal = chat.Append(Speaker.Assistant, "");
        book.Markdown("01  /  Summary", "# Samples\n\nEdit the station names and press **F9** to count them.");
        cell = book.CodeCell("02  /  Stations", "Pier 62\nHarbor Island\nAlki", (text, token) =>
        {
            token.ThrowIfCancellationRequested();
            var rows = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            return Task.FromResult(new CellResult($"**{rows.Length} stations** · {rows.Distinct().Count()} distinct\n\n" +
                string.Join("\n", rows.Take(8).Select((s, n) => $"- {n + 1:00}   {s}"))));
        });
        editor.Language = new StationLanguage();
        editor.CopyRequested += text =>
        {
            if (!Console.IsOutputRedirected && text.Length <= 64_000)
                Console.Write(Clipboard.ClipboardService.TerminalCopy(text, !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TMUX")), 256_000));
        };
        editor.Highlight = (_, text) => [new LayoutSpan(text, text.StartsWith('#') ? Rgb.Cyan : text.StartsWith('|') ? Rgb.Purple : Rgb.White)];
        commands = new(Tabs.Select((title, index) => new Command(title, () => Select(index)).Shortcut($"F{index + 3}")).ToArray());
    }
    private sealed class StationLanguage : ILanguageService
    {
        public ValueTask<EditorAnalysis> AnalyzeAsync(TextSnapshot text, CancellationToken token)
        {
            int start = -1;
            var folds = new List<Fold>();
            for (int i = 0; i < text.LineCount; i++)
            {
                token.ThrowIfCancellationRequested();
                if (!text.GetLine(i).StartsWith("```", StringComparison.Ordinal)) continue;
                if (start < 0) start = i; else { folds.Add(new(start, i)); start = -1; }
            }
            return new(new EditorAnalysis(start < 0 ? [] : [new Diagnostic(text.LineStart(start), 3, "Missing end fence")], folds));
        }
        public ValueTask<IReadOnlyList<string>> CompleteAsync(TextSnapshot text, int offset, CancellationToken token) =>
            ValueTask.FromResult<IReadOnlyList<string>>(["Pier 62", "Harbor Island", "Alki"]);
    }
    private void Select(int index)
    {
        tab = index;
        Stage.Input.Focus(index switch { 0 => guide.Id, 1 => diff.Id, 2 => chat.Id, 3 => book.Editor(cell).Id, _ => editor.Id });
    }
    public override void Leave() => book.Cancel(cell);
    public override void OnKey(KeyInput key)
    {
        if (key.Key == ConsoleKey.Q && tab < 3) Stage.Quit();
    }
    public override void Draw(Frame f)
    {
        var t = f.Theme;
        f.UseCommands(commands);
        if (f.Bounds.Width < 24 || f.Bounds.Height < 9) { f.Text(f.Bounds, "Resize to 24 x 9"); return; }
        f.Region("masthead", f.Bounds.Row(2, 2), tab, (c, _) =>
        {
            c.Fill(c.Bounds, t.Surface);
            c.Text(2, 0, $"FIELD DESK   /   {Tabs[tab].ToUpperInvariant()}", t.Primary, CellStyle.Bold);
            c.Fill(2, 1, c.Width - 4, 1, t.Surface, c.Ascii ? '-' : '─', t.Muted);
        });
        var page = f.Bounds.Row(5, f.Bounds.Height - 8).Inset(2, 0);
        if (tab == 2 && chars < Message.Length)
        {
            int n = f.ReducedMotion || f.Snapshot ? Message.Length - chars : Math.Min(3, Message.Length - chars);
            chat.AppendText(signal, Message.Substring(chars, n)); chars += n;
            if (chars < Message.Length) f.RedrawAfter(TimeSpan.FromMilliseconds(55));
        }
        f.Widget(tab switch { 0 => guide, 1 => diff, 2 => chat, 3 => book, _ => editor }, page);
        f.Text(f.Bounds.Row(f.Bounds.Height - 2), tab == 0 ? $"  {samples} collected    10,000 records   /   {guide.Flow.MeasuredCount} measured blocks" :
            tab == 1 ? "  Space split / unified    n/p changes" : "  F3 logbook    Esc close", t.Muted);
        f.CommandBar(f.Bounds.Row(f.Bounds.Height - 1).Inset(2, 0), commands);
    }
}
