using Masrah.Workspaces;
using System.Numerics;
using static Masrah.Playground.Showroom;
using static System.MathF;

namespace Masrah.Playground;

/// <summary>Responsive workbench: the same controls and selection survive changing pane geometry.</summary>
public sealed class Skyport : Scene
{
    private static readonly string[] Destinations = ["Tokyo", "Acre", "Vancouver", "Miami", "Seattle", "Dubai", "Cairo", "Osaka", "Lisbon", "Reykjavik", "Bali"];
    private readonly DataGrid<int> board;
    private readonly Dictionary<int, string> gates = [];
    private readonly HashSet<int> sent = [];
    private readonly RichTextEditor editor = new("notes");
    private readonly LogViewer journal = new("journal", capacity: 256);
    private readonly CommandMap actions;
    private readonly CommandPalette commands;
    private readonly ContextMenu context;
    private readonly Dock layout;
    private readonly SplitPane divider;
    private readonly Tabs activity = Tabs.Create("activity").Options("Dispatch log", "Handoff notes");
    private readonly Tabs compact = Tabs.Create("pane").Options("Schedule", "Radar", "Journal");
    private readonly Dictionary<int, string> notes = [];
    private int lastId = -1;
    private int record;
    private bool waitingOnly;
    public int Current => board.Selected;
    public int Dispatched => sent.Count;
    public int VisibleCount => board.Count;
    private static string Call(int n) => $"MS {n + 10000:D5}";
    private string Gate(int n) => gates.TryGetValue(n, out var name) ? name : $"{(char)('A' + n % 4)}{n * 7 % 23 + 1:D2}";
    public Skyport()
    {
        board = new("flights", Enumerable.Range(0, 10000).ToArray(),
            new("FLIGHT", 10, Call, Compare: (a, b) => a.CompareTo(b)),
            new("ROUTE", Track.Fill(), n => Destinations[n % Destinations.Length]),
            new("GATE", 6, Gate, UpdateGate), new("STATE", 7, n => sent.Contains(n) ? "AIR" : "READY"));
        actions = new(
            Command.Create("dispatch", "Dispatch", Dispatch).Shortcut("F4").When(() => board.Count > 0 && !sent.Contains(Current)),
            Command.Create("filter", "Only ready", Filter).Shortcut("F5"),
            Command.Create("gate", "Reassign gate", MoveGate).Shortcut("F6").When(() => board.Count > 0),
            Command.Create("flip", "Change view", Next).Shortcut("F7"),
            Command.Create("find", "Commands", Search).Shortcut("F3"));
        commands = actions.Palette("commands");
        context = new("local", actions["dispatch"], actions["gate"], actions["filter"]);
        divider = new("split", Edge.Left, 44, new View(44, 20, Schedule)) { Minimum = 38, Reserve = 39 };
        layout = Dock.Create().Add(new SplitPane("horizontal", Edge.Bottom, 11, new View(80, 11, Activity)) { Minimum = 6, Reserve = 10 })
            .Add(divider).Fill(new View(55, 18, Radar));
        editor.Highlight = (text, index) => char.IsDigit(text[index]) ? Gold : null;
        Log("Airport network synchronized.   10,000 scheduled flights");
        Log("Shift+arrows resize a column. Space sorts. Enter edits a gate.");
        Log("Right-click for dispatch commands. Drag the dividers to rearrange the desk.");
    }
    private void Search() => commands.Open();
    public override void Enter() => Stage.Input.Focus("flights");
    private void Log(string line) => journal.Append($"{++record:D3}   {line}");
    private void UpdateGate(int n, string value)
    {
        value = value.Trim().ToUpperInvariant();
        if (value.Length is < 1 or > 5 || !value.All(char.IsAsciiLetterOrDigit)) throw new FormatException("Use 1-5 letters or digits.");
        gates[n] = value;
        Log($"{Call(n)}   Gate changed to {value}");
    }
    private void MoveGate() => UpdateGate(Current, $"T{(Current + record) % 99:D2}");
    private void Dispatch()
    {
        var n = Current;
        if (!sent.Add(n)) return;
        Log($"{Call(n)}   Cleared from {Gate(n)} to {Destinations[n % Destinations.Length]}");
        if (waitingOnly) board.Filter(i => !sent.Contains(i));
        else board.Row++;
    }
    private void Filter()
    {
        waitingOnly = !waitingOnly;
        board.Filter(waitingOnly ? i => !sent.Contains(i) : null);
        Log($"Filter: {(waitingOnly ? "ready" : "all")}   {board.Count:N0} rows");
    }
    private void Next()
    {
        if (small) compact.SelectedIndex = (compact.SelectedIndex + 1) % 3;
        else activity.SelectedIndex = 1 - activity.SelectedIndex;
    }
    private void Schedule(Frame f, Rect area)
    {
        var body = Card(f, area, $"DEPARTURES   /   {board.Count:N0}   {(waitingOnly ? "READY" : "ALL")}", Mint);
        using var group = f.Input.Scope("roster");
        f.Widget(board, body);
    }
    private void Activity(Frame f, Rect area)
    {
        var body = Card(f, area, "GROUND SERVICES", Iris);
        f.Widget(activity, body.Row(0));
        f.Widget(activity.SelectedIndex == 0 ? journal : editor, body.Below(2));
    }
    private void Radar(Frame f, Rect area)
    {
        var body = Card(f, area, "SECTOR  7  /  RADAR", Ice);
        if (board.Count == 0 || body.Height < 5) { f.Text(body, "No scheduled departures"); return; }
        var (plot, stats) = body.SplitLeft(body.Width > 34 ? body.Width - 16 : body.Width);
        var art = f.Artwork(plot, Ink);
        var surface = art.Surface;
        var pen = new Sketch(surface);
        var mid = new Vector2(surface.Width / 2f, surface.Height / 2f);
        var radius = Math.Min(mid.X, mid.Y) * .92f;
        var angle = (float)(f.Seconds % 5 * Tau / 5);
        var sweep = new Vector2(Cos(angle), Sin(angle));
        for (var j = 0; j < surface.Height; j++)
            for (var i = 0; i < surface.Width; i++)
            {
                var point = (new Vector2(i, j) - mid) / radius;
                var d = point.Length();
                if (d > 1) continue;
                var value = Vector2.Dot(point, sweep);
                var side = point.X * sweep.Y - point.Y * sweep.X;
                var power = side > 0 && value > 0 ? .5f * Math.Max(0, value - side) * (1 - .45f * d) : 0;
                surface.Add(i, j, new Vector3(.01f, .8f, .72f) * (.08f + power));
            }
        for (var i = 1; i <= 4; i++) pen.Ring(mid.X, mid.Y, i * radius / 4, .8f * art.Scale, new(.04f, .44f, .48f));
        pen.Line(mid, mid + radius * sweep, Mint, 1.2f * art.Scale);
        for (var i = 0; i < 25; i++)
        {
            var n = Current + i;
            var arc = n * 2.39f + (float)f.Seconds * .06f;
            var p = mid + new Vector2(Cos(arc), Sin(arc)) * radius * (.25f + n * 31 % 70 / 100f);
            var color = i == 0 ? Gold : Mint;
            if (i == 0) pen.Ring(p.X, p.Y, 4 * art.Scale, 1.3f * art.Scale, color.ToVector());
            surface.Glow(p.X, p.Y, color.ToVector(), (i == 0 ? 2 : 1) * art.Scale, 1.4f);
        }
        art.Present();
        f.Text(stats.Row(0), Call(Current), Gold, CellStyle.Bold);
        f.Text(stats.Row(1), Destinations[Current % Destinations.Length], Rgb.White);
        f.Text(stats.Row(3), "GATE  " + Gate(Current), Mint);
        f.Text(stats.Row(5), $"FL  {220 + Current % 16 * 10}", Muted);
        f.Text(stats.Row(6), $"HDG {Current * 13 % 360:000}", Muted);
        if (stats.Height >= 11 && !stats.IsEmpty) f.Button("send", stats.Row(stats.Height - 3, 3), actions["dispatch"]);
        if (!f.Paused) f.RequestNextFrame("Radar");
    }
    private bool small;
    public override void Draw(Frame f)
    {
        Head(f, "SKYPORT", $"NETWORK OPS    /    {sent.Count:D3} DISPATCHED", Ice);
        if (f.Bounds.Width < 37 || f.Bounds.Height < 14) { f.Text(f.Bounds.Row(2), "SKYPORT  /  37 x 14"); return; }
        f.UseCommands(actions);
        var body = f.Bounds.Row(3, f.Bounds.Height - 7).Inset(1, 0);
        if (Current != lastId)
        {
            if (lastId >= 0) notes[lastId] = editor.Buffer.Text;
            lastId = Current;
            editor.Buffer.Set(notes.GetValueOrDefault(lastId, $"{Call(lastId)} / handoff\nConfirm runway clearance."));
        }
        small = body.Width < 85 || body.Height < 21;
        if (!small) f.Widget(layout, body);
        else
        {
            f.Widget(compact, body.Row(0));
            var content = body.Below(2);
            if (compact.SelectedIndex == 0) Schedule(f, content);
            else if (compact.SelectedIndex == 1) Radar(f, content);
            else Activity(f, content);
        }
        f.ShortcutBar(f.Bounds.Row(f.Bounds.Height - 3).Inset(2, 0), actions);
        Status(f, small ? "Compact desk   /   F7 changes pane" : "Drag a divider or focus it and use arrows. Enter collapses it. F7 opens notes.",
            " F3 commands   F4 dispatch   F5 filter   F6 reassign   Space sort   Enter edit   Tab focus");
        f.Widget(context, body);
        f.Center(commands);
    }
}
