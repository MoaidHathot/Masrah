namespace Masrah.Charts;

public readonly record struct Quote(DateTimeOffset Time, Candle Price, long Volume);

/// <summary>OHLCV viewer. When a column represents multiple samples its wick includes every high and low.</summary>
public sealed class MarketChart(IReadOnlyList<Quote> quotes)
{
    private int cursor = -1, window;
    private readonly List<Candle> candles = [];
    private readonly List<double> volumes = [];
    public int Selected => cursor < 0 || cursor >= quotes.Count ? quotes.Count - 1 : cursor;
    private (int First, int Size) Range()
    {
        var size = window == 0 ? quotes.Count : Math.Min(window, quotes.Count);
        return (Math.Clamp(Selected - size / 2, 0, quotes.Count - size), size);
    }

    public bool Handle(InputEvent input, Rect area)
    {
        if (area.IsEmpty || quotes.Count == 0) return false;
        var (first, size) = Range();
        if (input is MouseInput m && area.Contains(m.X, m.Y))
        {
            if (m is { Kind: MouseKind.Press, Button: 0 })
            {
                cursor = first + (int)((long)(m.X - area.X) * size / area.Width);
                return true;
            }
            if (m.Kind is MouseKind.WheelUp or MouseKind.WheelDown)
                input = new KeyInput(m.Kind == MouseKind.WheelUp ? ConsoleKey.UpArrow : ConsoleKey.DownArrow);
        }
        if (input is not KeyInput { Kind: not KeyEventKind.Release } key) return false;
        switch (key.Key)
        {
            case ConsoleKey.Home: cursor = -1; window = 0; break;
            case ConsoleKey.LeftArrow: cursor = Math.Max(0, Selected - 1); break;
            case ConsoleKey.RightArrow: cursor = Math.Min(quotes.Count - 1, Selected + 1); break;
            case ConsoleKey.PageUp: cursor = Math.Max(0, Selected - size); break;
            case ConsoleKey.PageDown: cursor = (int)Math.Min(quotes.Count - 1, (long)Selected + size); break;
            case ConsoleKey.UpArrow: window = Math.Max(1, size / 2); break;
            case ConsoleKey.DownArrow: window = size > quotes.Count / 2 ? 0 : size * 2; break;
            default: return false;
        }
        return true;
    }

    public void Draw(Canvas canvas, Rect area, Theme theme)
    {
        area = area.Intersect(canvas.Clip);
        if (area.IsEmpty) return;
        canvas.Fill(area, theme.Background);
        if (quotes.Count == 0) return;
        var current = quotes[Selected];
        var price = current.Price;
        canvas.Text(area.X, area.Y, $"{current.Time:yyyy-MM-dd HH:mm}  O {price.Open:G6} H {price.High:G6} L {price.Low:G6} C {price.Close:G6} V {current.Volume:N0}", theme.Primary, maxWidth: area.Width);
        if (area.Height < 3) return;
        var (first, size) = Range();
        int count = Math.Min(size, Math.Max(1, area.Width / 2));
        candles.Clear(); volumes.Clear();
        double peak = 1;
        int selected = 0;
        for (int i = 0; i < count; i++)
        {
            int start = first + (int)((long)i * size / count), end = first + (int)((long)(i + 1) * size / count);
            var initial = quotes[start].Price;
            double min = initial.Low, max = initial.High, total = 0;
            for (int j = start; j < end; j++)
            {
                var q = quotes[j];
                min = Math.Min(q.Price.Low, min);
                max = Math.Max(q.Price.High, max);
                total += Math.Max(0, q.Volume);
            }
            if (Selected >= start && Selected < end) selected = i;
            candles.Add(new(initial.Open, max, min, quotes[end - 1].Price.Close));
            volumes.Add(total);
            peak = Math.Max(peak, total);
        }
        int bars = area.Height / 5;
        var plot = area.Row(1, area.Height - 2 - bars);
        Plots.Candles(canvas, plot, candles, theme.Success, theme.Danger);
        for (int i = 0; i < count; i++)
        {
            int left = area.X + i * area.Width / count, right = area.X + (i + 1) * area.Width / count;
            int height = (int)Math.Round(volumes[i] * bars / peak);
            canvas.Fill(new Rect(left, area.Bottom - height, Math.Max(1, right - left - 1), height), i == selected ? theme.Accent : theme.Muted);
            if (i == selected) canvas.Set((left + right) / 2, plot.Bottom, canvas.Ascii ? '^' : '▲', theme.Accent);
        }
    }
}
