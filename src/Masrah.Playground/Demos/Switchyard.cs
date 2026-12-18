using Masrah.Workspaces;

namespace Masrah.Playground;

/// <summary>Set the turnout before a train enters the junction. Occupied platforms block dispatch.</summary>
public sealed class Switchyard : Scene
{
    private sealed record Service(int Number, int Platform, int Dwell);
    private readonly List<Service> queue = [];
    private readonly int[] occupied = new int[3];
    private readonly DataGrid<Service> timetable;
    private int turnout, serial, distance;
    private double clock;
    private bool hold;
    private string notice = "Signal clear. Route service 01 to platform 2.";
    public int Delivered { get; private set; }
    public int Penalties { get; private set; }

    public Switchyard()
    {
        timetable = new("services", queue, new("TRAIN", 12, s => $"NW {s.Number:D2}"),
            new("PLATFORM", 12, s => (s.Platform + 1).ToString()), new("DWELL", Track.Fill(), s => $"{s.Dwell} s"));
        timetable.Invoked += s => Set(s.Platform);
        for (var i = 0; i < 6; i++) Enqueue();
    }
    private void Enqueue()
    {
        serial++;
        queue.Add(new(serial, (serial * 7 + serial / 3) % 3, 4 + serial * 5 % 9));
    }
    private void Set(int position)
    {
        if (distance >= 5) { notice = "Switch locked until the train clears."; return; }
        turnout = position;
        notice = $"Route set to platform {turnout + 1}.";
    }
    private void Advance()
    {
        for (var i = 0; i < occupied.Length; i++) occupied[i] = Math.Max(0, occupied[i] - 1);
        if (distance == 4 && occupied[turnout] > 0)
        {
            notice = "Red signal: platform occupied. Hold or reroute.";
            Penalties++;
            return;
        }
        if (++distance < 8) return;
        var train = queue[0];
        if (turnout == train.Platform) { notice = $"NW {train.Number:D2} arrived on time."; Delivered++; }
        else { notice = $"NW {train.Number:D2} sent to the wrong platform."; Penalties += 3; }
        occupied[turnout] = train.Dwell;
        distance = 0;
        queue.RemoveAt(0);
        Enqueue();
        timetable.SetItems(queue);
    }
    public override void OnKey(KeyInput key)
    {
        switch (key.Key)
        {
            case >= ConsoleKey.D1 and <= ConsoleKey.D3: Set(key.Key - ConsoleKey.D1); break;
            case ConsoleKey.P: hold = !hold; break;
            case ConsoleKey.N: Advance(); break;
        }
    }
    public override void Draw(Frame f)
    {
        var c = f.Canvas;
        if (c.Width < 42 || c.Height < 16) { f.Text(f.Bounds, "SWITCHYARD / resize to 42 x 16"); return; }
        var elapsed = !hold && !f.Paused && !f.Snapshot;
        if (elapsed)
        {
            clock += Math.Min(f.Delta.TotalSeconds, 8);
            while (clock >= 1) { Advance(); clock--; }
            f.RequestNextFrame("Railway clock");
        }
        var train = queue[0];
        f.Text(f.Bounds, $" SWITCHYARD   /   NW {train.Number:D2} NEEDS P{train.Platform + 1}    ARRIVED {Delivered}    PENALTIES {Penalties}    {(hold ? "HOLD" : "LIVE")}", f.Theme.Primary, CellStyle.Bold);
        var area = f.Bounds.Row(2, Math.Max(8, c.Height / 2));
        var tracks = f.Panel(area, " INTERLOCKING ");
        var fork = tracks.X + tracks.Width / 2;
        var mid = tracks.Y + tracks.Height / 2;
        var last = tracks.Right - 11;
        int Platform(int i) => mid + (i - 1) * Math.Max(1, tracks.Height / 3);
        c.HorizontalLine(tracks.X, mid, fork - tracks.X, f.Theme.Primary, '=');
        for (var y = Platform(0); y <= Platform(2); y++) c.Set(fork, y, '|', f.Theme.Muted);
        for (var i = 0; i < 3; i++)
        {
            var y = Platform(i);
            var ink = occupied[i] != 0 ? f.Theme.Danger : turnout == i ? f.Theme.Success : f.Theme.Muted;
            c.HorizontalLine(fork + 1, y, last - fork - 1, ink, '=');
            var slot = new Rect(last, y, 11, 1);
            if (f.Control($"platform{i}", slot).Activated) Set(i);
            f.Text(slot, occupied[i] == 0 ? $"[P{i + 1}] OPEN" : $"[P{i + 1}] {occupied[i],2}s", ink, CellStyle.Bold);
        }
        c.Set(fork, Platform(turnout), '>', f.Theme.Accent);
        var pos = distance + (distance == 4 && occupied[turnout] > 0 ? 0 : clock);
        var x = pos < 5 ? tracks.X + (int)(pos * (fork - tracks.X - 6) / 5) : fork + (int)((pos - 5) * (last - fork - 6) / 3);
        c.Text(x, pos < 5 ? mid : Platform(turnout), $"[{train.Number:D2}]=>", f.Theme.Background, CellStyle.Bold, background: f.Theme.Accent);
        f.Text(f.Bounds.Row(area.Bottom), "  " + notice, f.Theme.Warning);
        f.Widget(timetable, f.Bounds.Row(area.Bottom + 1, c.Height - area.Bottom - 2).Inset(2, 0));
        f.Text(f.Bounds.Row(c.Height - 1), " 1/2/3 route   P pause   N step one second   Click a service to set its platform", f.Theme.Muted);
    }
}
