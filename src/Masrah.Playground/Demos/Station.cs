namespace Masrah.Playground;

// The table and event log look up only the rows that fit on screen.
public sealed class Station : Scene
{
    private static readonly string[] Stops = ["Seattle", "Tacoma", "Olympia", "Vancouver", "Portland"];
    private readonly Tabs tabs = Tabs.Create("views").Options("Trains", "Routes", "Journal", "Log", "Filter");
    private readonly Table schedule = new Table("trains", 100_000,
        [new("TIME", 6), new("DESTINATION", Track.Fill()), new("TRAIN", 8), new("GATE", 5)],
        (i, column) => column switch
        {
            0 => $"{(i / 4 + 6) % 24:00}:{i % 4 * 15:00}",
            1 => Stops[i % Stops.Length],
            2 => $"NW{i + 1:00000}",
            _ => $"{i % 12 + 1:00}"
        }).CacheRows(64);
    private readonly TreeView routes = new("routes",
        new TreeNode("Cascades", new TreeNode("Seattle"), new TreeNode("Tacoma"), new TreeNode("Portland")),
        new TreeNode("Coast", new TreeNode("Olympia"), new TreeNode("Vancouver")));
    private readonly MarkdownView journal = new("journal", """
        # Night service

        The **Midnight Express** leaves from `Platform 3`.
        Look for the *silver* carriages by the clock tower.

        > Mind the gap when boarding.

        - Keep your ticket handy
        - Ask the conductor for a window seat

        [Masrah on GitHub](https://github.com/MoaidHathot/Masrah)
        """);
    private readonly VirtualList log = new("log", 1_000_000, static (f, area, i, selected) =>
        f.Text(area, $"Event {i + 1:0000000}   {Stops[i % Stops.Length]}", selected ? f.Theme.Background : f.Theme.Text));
    private readonly SelectionList filter = new("filter", Stops, multiple: true);
    private readonly Chart chart = Chart.Bars([0.2, 0.4, 0.6, 0.5, 0.3, 0.7, 1, 0.7, 0.4, 0.3, 0.2]);
    private readonly Menu menu;
    private readonly IWidget[] views;

    public Station()
    {
        views = [schedule, routes, journal, log, filter];
        menu = new Menu("actions", new("First train", () => { schedule.SelectedIndex = 0; tabs.SelectedIndex = 0; }),
            new("Last event", () => { log.SelectedIndex = log.Count - 1; tabs.SelectedIndex = 3; }),
            new("Change palette", () => Stage.NextTheme()));
    }

    public override void Draw(Frame f)
    {
        var body = f.Panel(f.Bounds.Center(108, 30), "KING STREET   /   DEPARTURES");
        f.Widget(tabs, body.Row(1));
        var work = body.Row(3, body.Height - 5);
        var (main, side) = work.SplitLeft(work.Width >= 70 ? work.Width - 27 : work.Width, 2);
        f.Widget(views[tabs.SelectedIndex], main);
        if (!side.IsEmpty)
        {
            f.Text(side.Row(0), "TRAFFIC   /   24H", f.Theme.Primary, CellStyle.Bold);
            f.Widget(chart, side.Row(2, 6));
            f.Text(side.Row(10), "QUICK ACTIONS", f.Theme.Primary, CellStyle.Bold);
            f.Widget(menu, side.Row(12, 3));
        }
        f.Text(body.Row(body.Height - 1), "Tab focus   Arrows navigate   Enter choose   Home / End jump", f.Theme.Muted);
    }
}
