using SkiaSharp;

namespace Masrah.Media;

/// <summary>Small, composable math boxes for application labels and plots. There is no
/// interpreter. Use DiagramRenderers.Register for a complete TeX or MathML provider.</summary>
public abstract record Equation
{
    internal sealed record Box(float Width, float Above, float Below, Action<SKCanvas, float, float> Draw);
    private protected Equation() { }
    public abstract string PlainText { get; }
    public static Equation Symbol(string text) => new Label(DisplayText.Sanitize(text));
    public static Equation Row(params Equation[] terms) => new Sequence(terms.ToArray());
    public static Equation Fraction(Equation numerator, Equation denominator) => new Ratio(numerator, denominator);
    public static Equation Root(Equation content) => new Radical(content);
    public Equation Power(Equation exponent) => new Script(this, exponent, false);
    public Equation Subscript(Equation subscript) => new Script(this, subscript, true);
    internal abstract Box Layout(SKTypeface type, SKPaint paint, float size);
    private sealed record Label(string Value) : Equation
    {
        public override string PlainText => Value;
        internal override Box Layout(SKTypeface type, SKPaint paint, float size)
        {
            using var font = new SKFont(type, size);
            var metrics = font.Metrics;
            return new(font.MeasureText(Value) + 2, -metrics.Ascent, metrics.Descent, (c, x, y) =>
            {
                using var f = new SKFont(type, size);
                c.DrawText(Value, x + 1, y, SKTextAlign.Left, f, paint);
            });
        }
    }
    private sealed record Sequence(Equation[] Terms) : Equation
    {
        public override string PlainText => string.Concat(Terms.Select(t => t.PlainText));
        internal override Box Layout(SKTypeface type, SKPaint paint, float size)
        {
            if (Terms.Length == 0) return Symbol("").Layout(type, paint, size);
            var boxes = Terms.Select(t => t.Layout(type, paint, size)).ToArray();
            return new(boxes.Sum(b => b.Width), boxes.Max(b => b.Above), boxes.Max(b => b.Below), (c, x, y) =>
            { foreach (var b in boxes) { b.Draw(c, x, y); x += b.Width; } });
        }
    }
    private sealed record Ratio(Equation A, Equation B) : Equation
    {
        public override string PlainText => $"({A.PlainText})/({B.PlainText})";
        internal override Box Layout(SKTypeface type, SKPaint paint, float size)
        {
            var top = A.Layout(type, paint, size * .85f); var bottom = B.Layout(type, paint, size * .85f);
            float width = Math.Max(top.Width, bottom.Width) + size * .25f, axis = size * .24f, gap = size * .12f;
            return new(width, top.Above + top.Below + gap + axis, bottom.Above + bottom.Below + gap - axis, (c, x, y) =>
            {
                top.Draw(c, x + (width - top.Width) / 2, y - axis - gap - top.Below);
                c.DrawLine(x, y - axis, x + width, y - axis, paint);
                bottom.Draw(c, x + (width - bottom.Width) / 2, y - axis + gap + bottom.Above);
            });
        }
    }
    private sealed record Script(Equation Base, Equation Value, bool Lower) : Equation
    {
        public override string PlainText => $"{Base.PlainText}{(Lower ? '_' : '^')}({Value.PlainText})";
        internal override Box Layout(SKTypeface type, SKPaint paint, float size)
        {
            var a = Base.Layout(type, paint, size); var b = Value.Layout(type, paint, size * .65f);
            float offset = Lower ? .35f * size : -.55f * size;
            return new(a.Width + b.Width, Math.Max(a.Above, b.Above - offset), Math.Max(a.Below, b.Below + offset),
                (c, x, y) => { a.Draw(c, x, y); b.Draw(c, x + a.Width, y + offset); });
        }
    }
    private sealed record Radical(Equation Value) : Equation
    {
        public override string PlainText => $"sqrt({Value.PlainText})";
        internal override Box Layout(SKTypeface type, SKPaint paint, float size)
        {
            var b = Value.Layout(type, paint, size); float lead = size * .65f, h = b.Above + .08f * size;
            return new(lead + b.Width, h, b.Below, (c, x, y) =>
            {
                c.DrawLine(x, y - h / 4, x + lead / 3, y + b.Below, paint);
                c.DrawLine(x + lead / 3, y + b.Below, x + lead, y - h, paint);
                c.DrawLine(x + lead, y - h, x + lead + b.Width, y - h, paint);
                b.Draw(c, x + lead, y);
            });
        }
    }
    public RgbImage Rasterize(int width, int height, Rgb ink, Rgb paper, string family = "serif")
    {
        if (width is < 1 or > 4096 || height is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(width));
        using var face = SKTypeface.FromFamilyName(family);
        using var paint = new SKPaint { Color = new(ink.R, ink.G, ink.B), IsAntialias = true, StrokeWidth = 1.8f };
        var box = Layout(face, paint, 48);
        using var target = new SKBitmap(width, height);
        using (var c = new SKCanvas(target))
        {
            c.Clear(SKColors.Transparent);
            float k = Math.Min(width / (box.Width + 6), height / (box.Above + box.Below + 6));
            c.Translate(width / 2f, height / 2f); c.Scale(k); box.Draw(c, -box.Width / 2, (box.Above - box.Below) / 2);
        }
        return SkiaDecoder.Raster(target, paper);
    }
}
