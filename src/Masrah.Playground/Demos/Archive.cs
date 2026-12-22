using Masrah.Workspaces;

namespace Masrah.Playground;

/// <summary>Search the embedded handbook offline. Never open a file from the user's machine.</summary>
public sealed class Archive : Scene
{
    private sealed record Article(string Title, string Markdown);
    private readonly TextField query = new(96);
    private readonly Markdown.MarkdownReader reader = new("article", "");
    private readonly Stack<Article> history = new();
    private readonly Operation<string, Article[]> search;
    private readonly VirtualList results;
    private Article[] catalogue = [], matches = [];
    private Article? article;
    private string requested = "";
    private bool opened;
    public Archive()
    {
        results = new("matches", 0, (f, row, i, selected) => f.Text(row, matches[i].Title, selected ? f.Theme.Background : f.Theme.Text));
        results.Invoked += Open;
        search = new Operation<string, Article[]>((term, _, token) => Task.Run(() => catalogue
            .Where(a => a.Markdown.Contains(term, StringComparison.OrdinalIgnoreCase) || a.Title.Contains(term, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(a => a.Title.Contains(term, StringComparison.OrdinalIgnoreCase)).ToArray(), token)).Debounce(120.Milliseconds());
    }
    public override void Enter()
    {
        if (catalogue.Length == 0)
        {
            var assembly = typeof(Archive).Assembly;
            catalogue = assembly.GetManifestResourceNames().Where(n => n.StartsWith("Handbook.", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal).SelectMany(name =>
                {
                    using var text = new StreamReader(assembly.GetManifestResourceStream(name)!);
                    var source = text.ReadToEnd().ReplaceLineEndings("\n");
                    return source.Split("\n## ", StringSplitOptions.RemoveEmptyEntries)
                        .Select(s => new Article(s.Split('\n', 2)[0].TrimStart('#', ' '), s.StartsWith('#') ? s : "## " + s));
                }).ToArray();
        }
        matches = catalogue;
        results.Resize(matches.Length);
        query.Set("");
        requested = "";
        opened = false;
        Open(matches.Length > 1 ? 1 : 0);
        results.SelectedIndex = matches.Length > 1 ? 1 : 0;
        history.Clear();
        opened = false;
    }
    public override void Leave() => search.Cancel();
    private void Open(int index)
    {
        if ((uint)index >= matches.Length) return;
        if (article != null && article != matches[index]) history.Push(article);
        article = matches[index];
        reader.Source = article.Markdown;
        opened = true;
    }
    public override void OnKey(KeyInput key)
    {
        if (key.Key == ConsoleKey.F3) { opened = false; Stage.Input.Focus("query"); }
        if (key.Key == ConsoleKey.Backspace && history.TryPop(out var old))
        { reader.Source = old.Markdown; article = old; opened = true; }
    }
    public override void Draw(Frame f)
    {
        var c = f.Canvas;
        f.Text(f.Bounds, " THE ARCHIVE   /   MASRAH HANDBOOK", f.Theme.Primary, CellStyle.Bold);
        if (c.Width < 32 || c.Height < 12) return;
        var area = f.Bounds.Row(2, c.Height - 4).Inset(1, 0);
        var wide = area.Width >= 68;
        var (left, right) = area.SplitLeft(wide ? 31 : area.Width, 1);
        if (wide || !opened)
        {
            var submit = f.Field("query", left.Row(0, 4), query, "Search the handbook", "Try: shader");
            if (query.Text != requested)
            {
                requested = query.Text;
                if (requested.Length == 0) { search.Cancel(); matches = catalogue; results.Resize(matches.Length); }
                else { _ = search.Start(requested, f); matches = []; results.Resize(0); }
            }
            if (requested.Length != 0 && search.Result is { } found && found != matches)
            { matches = found; results.Resize(found.Length); results.SelectedIndex = 0; }
            f.Text(left.Row(4), search.IsRunning ? "Searching..." : $"{matches.Length} sections", f.Theme.Accent);
            f.Widget(results, left.Below(5));
            if (submit) { Open(0); if (opened && matches.Length > 0) f.Input.Focus("article"); }
        }
        if (wide || opened) f.Widget(reader, f.Panel(wide ? right : area, " READER "));
        f.Text(f.Bounds.Row(c.Height - 1), " F3 search   Tab switch pane   Enter read   Backspace history   PgUp/PgDn scroll", f.Theme.Muted);
    }
}
