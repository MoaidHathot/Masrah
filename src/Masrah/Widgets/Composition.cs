namespace Masrah;

/// <summary>Measured in terminal columns and rows. Implement this for custom composable widgets.</summary>
public interface IWidget
{
    int Width { get; }
    int Height { get; }
    void Draw(Frame frame, Rect area);
}

public sealed record Text(string Value, Rgb? Color = null, CellStyle Style = CellStyle.None) : IWidget
{
    public static Text Create(string text) => new(text);
    public int Width => DisplayText.Width(Value);
    public int Height => 1;
    public Text Bold() => this with { Style = Style | CellStyle.Bold };
    public void Draw(Frame frame, Rect area)
    {
        frame.Text(area, Value, Color, Style);
        frame.Semantics?.Add($"$text:{frame.Semantics.Nodes.Count}", Role.Text, Value, area.Row(0));
    }
}

public sealed record BigText(string Value, bool Animated = false, TitleEffect Effect = TitleEffect.Gradient) : IWidget
{
    private Theme? palette;
    public static BigText Create(string text) => new(text);
    public int Width => PixelFont.Measure(Value);
    public int Height => PixelFont.Rows;
    public BigText Shimmer() => this with { Animated = true };
    public BigText Gradient(Rgb from, Rgb to) => new BigText(Value, Animated, Effect)
    {
        palette = Themes.Aurora with { Primary = from, Secondary = Rgb.Lerp(from, to, 0.5), Accent = to }
    };
    public void Draw(Frame frame, Rect area)
    {
        var theme = palette ?? frame.Theme;
        frame.Canvas.PushClip(area);
        try
        {
            if (area.Width < Width || area.Height < Height)
                frame.Canvas.GradientText(area.X, area.Y, Value, theme, Animated && !frame.ReducedMotion ? frame.Seconds * 0.03 : 0);
            else PixelFont.Draw(frame.Canvas, area.X, area.Y, Value, theme, Animated && !frame.ReducedMotion ? frame.Seconds : 0, Effect, shadow: false);
        }
        finally { frame.Canvas.PopClip(); }
        if (Animated && !frame.ReducedMotion) frame.RequestNextFrame("BigText");
        frame.Semantics?.Add($"$title:{frame.Semantics.Nodes.Count}", Role.Text, Value, area);
    }
}

public sealed record Progress(double? Value, int Width = 30, bool IsAnimated = false, bool IsRainbow = false) : IWidget
{
    public static Progress Bar(double? value, int width = 30) => new(value, width);
    public int Height => 1;
    public Progress Animated() => this with { IsAnimated = true };
    public Progress Rainbow() => this with { IsRainbow = true };
    public void Draw(Frame frame, Rect area)
    {
        if (area.IsEmpty) return;
        frame.Semantics?.Add($"$progress:{frame.Semantics.Nodes.Count}", Role.ProgressBar, Value.HasValue ? $"{Value:P0}" : "Busy", area.Row(0),
            Value.HasValue ? SemanticState.None : SemanticState.Busy);
        var animate = !frame.ReducedMotion && (IsAnimated || Value is null);
        Widgets.Progress(frame.Canvas, area.X, area.Y, area.Width, Value, IsRainbow ? Themes.Synthwave : frame.Theme,
            animate ? frame.Seconds : 0, frame.Theme.Panel);
        if (animate) frame.RequestNextFrame();
    }
}

public sealed class Stack : IWidget
{
    private readonly IWidget[] children;
    private readonly bool horizontal;
    private readonly int spacing;
    private Stack(bool horizontal, int spacing, IWidget[] children)
    {
        this.children = children;
        this.horizontal = horizontal;
        this.spacing = Math.Max(0, spacing);
        if (children.Length == 0) return;
        var gaps = this.spacing * (children.Length - 1);
        Width = horizontal ? children.Sum(w => w.Width) + gaps : children.Max(w => w.Width);
        Height = horizontal ? children.Max(w => w.Height) : children.Sum(w => w.Height) + gaps;
    }
    public static Stack Vertical(params IWidget[] children) => new(false, 1, children);
    public static Stack Horizontal(params IWidget[] children) => new(true, 1, children);
    public Stack Gap(int cells) => new(horizontal, cells, children);
    public int Width { get; }
    public int Height { get; }
    public void Draw(Frame frame, Rect area)
    {
        var cursor = 0;
        foreach (var child in children)
        {
            var slot = horizontal ? new Rect(area.X + cursor, area.Y, child.Width, area.Height)
                : new Rect(area.X, area.Y + cursor, area.Width, child.Height);
            var clip = area.Intersect(slot.Center(child.Width, child.Height));
            if (!clip.IsEmpty)
            {
                frame.Canvas.PushClip(clip);
                try { child.Draw(frame, clip); }
                finally { frame.Canvas.PopClip(); }
            }
            cursor += (horizontal ? child.Width : child.Height) + spacing;
        }
    }
}

public sealed record Panel(IWidget Content, BoxStyle Border = BoxStyle.Rounded, int PaddingX = 2, int PaddingY = 1,
    bool Glowing = false) : IWidget
{
    public static Panel Rounded(IWidget content) => new(content);
    public Panel Padding(int cells) => this with { PaddingX = cells, PaddingY = cells };
    public Panel Glow() => this with { Glowing = true };
    public int Width => Content.Width + 2 * (1 + PaddingX);
    public int Height => Content.Height + 2 * (1 + PaddingY);
    public void Draw(Frame frame, Rect area)
    {
        var c = frame.Canvas;
        c.Occlude(area);
        c.Box(area, frame.Theme.Primary, frame.Theme.Panel, Border);
        if (Glowing && area.Width >= 2 && area.Height >= 2)
        {
            for (var x = 1; x < area.Width - 1; x++)
            {
                var color = frame.Theme.Spectrum((double)x / area.Width + frame.Seconds * 0.13);
                c.Set(area.X + x, area.Y, '─', color);
                c.Set(area.X + x, area.Bottom - 1, '─', color.Scale(0.8));
            }
            frame.RequestNextFrame();
        }
        var inner = area.Inset(Math.Max(1, PaddingX + 1), Math.Max(1, PaddingY + 1));
        if (inner.IsEmpty) return;
        c.PushClip(inner);
        try { Content.Draw(frame, inner); }
        finally { c.PopClip(); }
    }
}
