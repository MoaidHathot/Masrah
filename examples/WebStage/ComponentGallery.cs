using Masrah;
using Masrah.Charts;
using System.Numerics;

// The statements between the case label and break are also the editable lab body.
internal static class ComponentGallery
{
    private static readonly Lazy<string> Code = new(() =>
    {
        using var file = typeof(ComponentGallery).Assembly.GetManifestResourceStream("Components.cs")!;
        using var reader = new StreamReader(file);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    });

    internal static string Source(string name)
    {
        var marker = $"case \"{name}\":\n";
        var index = Code.Value.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0) return "";
        int first = index + marker.Length;
        var last = Code.Value.IndexOf("\n                break;", first, StringComparison.Ordinal);
        return Code.Value[first..last].Replace("                ", "");
    }

    internal static void Paint(Frame f, string name, int value)
    {
        var c = f.Canvas;
        var theme = f.Theme;
        c.Clear(theme.Background);
        c.Box(c.Bounds, theme.Primary);
        var body = c.Bounds.Inset(2, 1);
        switch (name)
        {
            case "Volume":
                c.Text(2, 2, $"Volume   {value}%", theme.Primary, CellStyle.Bold);
                Plots.Gauge(c, body.Row(3), value / 100d, theme.Primary, theme.Surface);
                break;
            case "SeriesChart":
                var data = Enumerable.Range(0, 100).Select(i => Math.Sin(i * .14 + value / 10d) * 40 + 50).ToArray();
                new SeriesChart { Style = SeriesStyle.Area }.Series("Tide", data, theme.Primary).Draw(c, body, theme.Background);
                break;
            case "Gauge":
                Plots.Gauge(c, body, value / 100d, theme.Primary, theme.Secondary, true);
                break;
            case "Controls":
                var input = new TextField();
                input.Set($"Expedition {value}");
                f.Field("trip", body.Row(0, 4), input, "Name");
                f.Button("save", body.Row(4, 3), "Save", value > 0);
                break;
            case "Progress":
                f.Text(body.Row(0), $"Indexing   {value} of 100", theme.Primary);
                f.Progress(body.Row(2), value / 100d);
                f.Text(body.Row(4), value == 100 ? "Ready" : "Working…", theme.Success);
                break;
            case "Heatmap":
                var samples = new double[6, 14];
                for (var y = 0; y < 6; y++)
                    for (var x = 0; x < 14; x++) samples[y,x] = .5 + .5 * Math.Cos(x * .6 + y + value * .1);
                Plots.Heatmap(c, body, samples, theme.Surface, theme.Primary);
                break;
            case "Scatter":
                var cloud = Enumerable.Range(1, 1200).Select(i => new Vector2(MathF.Cos(i * .1f), MathF.Sin(i * .1f)) * i / 1200).ToArray();
                var xy = new ScatterChart(cloud, new(-1), new(1));
                xy.View.Set(new Vector2(.5f), 1 + value / 50f);
                xy.Draw(c, body, theme);
                break;
            case "Treemap":
                var root = new Branch("Budget", 100, theme.Primary, new Branch("Data", 1 + value, theme.Accent),
                    new Branch("CPU", 100 - value, theme.Success, new Branch("UI", 40, theme.Secondary), new Branch("IO", 60, theme.Warning)));
                Plots.Tree(c, body, root);
                break;
            case "Waterfall":
                Plots.Waterfall(c, body, [15, 10, -8, value / 5, -5, 10, -8, 18], theme.Success, theme.Danger);
                break;
            case "Histogram":
                var random = new Random(21);
                var values = Enumerable.Range(0, 1500).Select(_ => random.NextDouble() + random.NextDouble()).ToArray();
                Plots.Bars(c, body, Plots.Histogram(values, 0, 2, 4 + value / 5), theme.Secondary);
                break;
            case "Map":
                var map = new GeoMap();
                map.View.Set(GeoMap.Normalize(new(35, 33)), 1 + value / 20f);
                map.Draw(c, body, theme.Background, theme.Secondary, [new Node("Acre", new(35, 33), theme.Primary)]);
                break;
            case "Network":
                var nodes = Enumerable.Range(0, 7).Select(i => new Node($"N{i}", default, theme.Primary));
                var graph = new NetworkLayout(nodes, [(0,1), (1,2), (1,3), (2,4), (4,5), (5,6), (1,6)]);
                for (int i = 0; i < value; i++) graph.Step();
                graph.Draw(c, body, theme.Secondary);
                break;
            case "OHLC":
                var quotes = Enumerable.Range(0, 24).Select(i => {
                    var close = 50 + 10 * Math.Sin(i * .4);
                    var open = 50 + 10 * Math.Sin((i - 1) * .4);
                    return new Quote(DateTimeOffset.UnixEpoch.AddHours(i), new Candle(open, Math.Max(open,close)+3, Math.Min(open,close)-3, close), 1 + i*7%9);
                }).ToArray();
                var market = new MarketChart(quotes);
                for (int i = 0; i < value / 5; i++) market.Handle(new KeyInput(ConsoleKey.LeftArrow), body);
                market.Draw(c, body, theme);
                break;
            case "Gantt":
                Plots.Gantt(c, body, [new Interval("Design", 0, 3, 0, theme.Primary),
                    new Interval("Build", 3, 5 + value / 20d, 3, theme.Secondary, 0),
                    new Interval("Ship", 10, 12, 5, theme.Accent, 1)], 0, 12);
                break;
            case "Flame":
                var branch = new Branch("Render", 100, theme.Secondary,
                    new Branch("Layout", value, theme.Primary, new Branch("Measure", value * .65, theme.Success)),
                    new Branch("Encode", 100 - value, theme.Warning));
                Plots.Tree(c, body, branch, flame: true);
                break;
            case "Graphics":
                var pixels = new PixelSurface(body.Width, body.Height);
                pixels.Shader(p => Rgb.Lerp(theme.Secondary, theme.Background, p.UV.Y));
                var pen = new Sketch(pixels);
                pen.Circle(value * pixels.Width / 100f, pixels.Height / 2, 6, theme.Warning.ToVector());
                pixels.Present(c, body.X, body.Y, theme.Background);
                break;
        }
    }
}
