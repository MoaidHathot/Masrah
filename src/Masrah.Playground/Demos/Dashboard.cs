namespace Masrah.Playground;

public sealed class Dashboard : Scene
{
    public override void Draw(Frame f)
    {
        var main = f.Bounds.Center(106, 29).Inset(1, 1);
        f.Text(main.Row(0), "MISSION CONTROL  /  SIMULATED TELEMETRY", f.Theme.Primary, CellStyle.Bold);
        var body = main.Below(2);
        Span<Rect> panes = stackalloc Rect[3];
        body.Split([Track.Fill(5), Track.Fill(4), Track.Fill(3)], panes, horizontal: body.Width >= 70, gap: 1);
        string[] labels = ["THRUST", "OXYGEN", "POWER"];
        for (var i = 0; i < panes.Length; i++)
        {
            var inner = f.Panel(panes[i], labels[i]);
            var t = f.Seconds * (0.8 + i * 0.3) + i * 2;
            static double Sample(double phase) => 0.54 + Math.Sin(phase) * 0.22 + Math.Cos(phase * 3.2) * 0.11;
            var value = Sample(t);
            f.Text(inner.Row(0), $"{value * 100:00.0}%", f.Theme.Text, CellStyle.Bold);
            if (inner.Height > 2) f.Progress(inner.Row(inner.Height - 1), value);
            if (inner.Height <= 4 || inner.Width < 1) continue;
            var layer = f.Artwork(inner.Row(2, inner.Height - 4), f.Theme.Panel);
            var graph = layer.Surface;
            var ink = f.Theme.Spectrum(i / 3.0);
            for (var x = 0; x < graph.Width; x++)
            {
                var y = (int)((1 - Sample(t - (graph.Width - x) / (8d * layer.Samples.Width))) * graph.Height);
                for (var row = y; row < graph.Height; row++)
                    graph.Blend(x, row, ink.ToVector(), row - y < layer.Scale ? 1 : 0.3f * (graph.Height - row) / graph.Height);
            }
            layer.Present();
        }
    }
}
