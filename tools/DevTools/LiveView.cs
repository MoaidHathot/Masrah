using Masrah;
using Masrah.Testing;

internal static class LiveView
{
    public static async Task<int> RunAsync(string name, bool snapshot)
    {
        using var stop = new CancellationTokenSource();
        await using var frames = Inspection.Connect(name, stop.Token).GetAsyncEnumerator();
        if (!await frames.MoveNextAsync()) throw new IOException("No frame was shared.");
        var latest = frames.Current;
        var history = new List<InspectedFrame>();
        int index = 0, selection = 0;
        bool hold = false;
        string status = "LIVE";
        var stage = Stage.Create();
        stage.Draw(Draw);
        if (snapshot)
        {
            Console.WriteLine(stage.RenderAt(120, 32, TimeSpan.Zero).ToPlainText());
            return 0;
        }
        var read = ReceiveAsync();
        try { return await stage.RunAsync(); }
        finally { stop.Cancel(); await read; }

        async Task ReceiveAsync()
        {
            try
            {
                while (await frames.MoveNextAsync())
                {
                    Interlocked.Exchange(ref latest, frames.Current);
                    stage.Invalidate();
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (IOException) { }
            finally { Volatile.Write(ref status, "DISCONNECTED"); stage.Invalidate(); }
        }

        void Draw(Frame f)
        {
            var next = Volatile.Read(ref latest);
            if (!hold && (history.Count == 0 || history[^1].Number != next.Number))
            {
                history.Add(next);
                if (history.Count > 90) history.RemoveAt(0);
                index = history.Count - 1;
            }
            foreach (var e in f.Input.Events)
            {
                if (e is not KeyInput k) continue;
                switch (k.Key)
                {
                    case ConsoleKey.Spacebar: hold = !hold; stage.Invalidate(); break;
                    case ConsoleKey.LeftArrow: hold = true; index = Math.Max(0, index - 1); break;
                    case ConsoleKey.RightArrow: hold = true; index = Math.Min(history.Count - 1, index + 1); break;
                    case ConsoleKey.UpArrow: selection--; break;
                    case ConsoleKey.DownArrow: selection++; break;
                }
            }
            var sample = history[index];
            var bounds = f.Bounds;
            f.Text(bounds.Row(0), $"DEVTOOLS  /  {name}   {(hold ? "HOLD" : Volatile.Read(ref status))}   #{sample.Number}   {sample.Seconds:F2}s    {sample.Allocated:N0} B allocated", f.Theme.Primary);
            f.Text(bounds.Row(1), $"Update {sample.UpdateUs:F0} µs   Draw {sample.DrawUs:F0} µs    Input → {sample.Route}    {string.Join(", ", sample.Animations)}", f.Theme.Muted);
            var (tree, screen) = bounds.Row(3, bounds.Height - 6).SplitLeft(Math.Min(33, bounds.Width / 3), 1);
            selection = Math.Clamp(selection, 0, Math.Max(0, sample.Elements.Length - 1));
            for (int row = 0, i = Math.Max(0, selection - tree.Height + 1); row < tree.Height && i < sample.Elements.Length; row++, i++)
                f.Text(tree.Row(row), $"{sample.Elements[i].Role}  {sample.Elements[i].Id}", i == selection ? f.Theme.Accent : f.Theme.Muted);
            for (int row = 0; row < Math.Min(screen.Height, sample.Rows.Length); row++) f.Text(screen.Row(row), sample.Rows[row]);
            if (sample.Rows.Length == 0) f.Text(screen, sample.Protected ? "Protected frame" : "Preview unavailable", f.Theme.Warning);
            if (sample.Elements.Length > 0)
            {
                var node = sample.Elements[selection];
                f.Text(bounds.Row(bounds.Height - 3), $"{node.Label}   {node.Bounds.X},{node.Bounds.Y}   {node.Bounds.Width}×{node.Bounds.Height}    {node.State}", f.Theme.Accent);
                if (selection > 0 && sample.Rows.Length > 0)
                {
                    var box = new Rect(screen.X + node.Bounds.X, screen.Y + node.Bounds.Y, node.Bounds.Width, node.Bounds.Height).Intersect(screen);
                    for (int y = box.Y; y < box.Bottom; y++)
                        for (int x = box.X; x < box.Right; x++) f.Canvas.SetBackground(x, y, f.Theme.Secondary.Scale(.4));
                }
            }
            f.Text(bounds.Row(bounds.Height - 1), "Space Hold / live    ← → Frame    ↑ ↓ Element    Esc Close", f.Theme.Primary);
        }
    }
}
