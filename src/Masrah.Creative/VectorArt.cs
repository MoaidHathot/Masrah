using System.Globalization;
using System.Numerics;
using System.Xml;
using System.Xml.Linq;

namespace Masrah.Creative;

/// <summary>Static, self-contained SVG geometry. Parse once and render at any pixel density.</summary>
public sealed partial class VectorArt
{
    private readonly record struct Paint(Rgb? Fill, Rgb? Stroke, float Width, float Alpha, float FillAlpha, float StrokeAlpha, bool EvenOdd);
    private sealed record Shape(Contour[] Paths, Paint Paint);
    private readonly List<Shape> shapes = [];
    private readonly Vector2 origin, size;
    private VectorArt(Vector2 origin, Vector2 size) => (this.origin, this.size) = (origin, size);

    public void Draw(PixelSurface target)
    {
        float scale = Math.Min(target.Width / size.X, target.Height / size.Y);
        var offset = (new Vector2(target.Width, target.Height) - size * scale) * .5f - origin * scale;
        var pen = new Sketch(target);
        var coverage = new float[target.Width];
        var crossings = new List<(float X, int Step)>();
        foreach (var shape in shapes)
        {
            var ink = shape.Paint;
            if (ink.Fill is { } fill) Fill(target, shape, fill.ToVector(), scale, offset, coverage, crossings);
            if (ink.Stroke is not { } color || ink.Width <= 0) continue;
            foreach (var path in shape.Paths)
            {
                var p = path.Points;
                for (int i = 1; i < p.Length + (path.Closed ? 1 : 0); i++)
                    pen.Line(p[i - 1] * scale + offset, p[i % p.Length] * scale + offset, color, ink.Width * scale, ink.Alpha * ink.StrokeAlpha);
            }
        }
    }

    // Four vertical subrows, analytic horizontal coverage. Intersections from all
    // contours share the same winding count, so letters and rings keep their holes.
    private static void Fill(PixelSurface target, Shape shape, Vector3 color, float scale, Vector2 offset,
        float[] coverage, List<(float X, int Step)> edges)
    {
        float top = target.Height, bottom = 0;
        foreach (var contour in shape.Paths)
        foreach (var p in contour.Points)
        {
            float y = p.Y * scale + offset.Y;
            top = Math.Min(top, y); bottom = Math.Max(bottom, y);
        }
        for (int y = (int)Math.Max(0, top); y < Math.Min(target.Height, bottom); y++)
        {
            Array.Clear(coverage);
            for (int sub = 0; sub < 4; sub++)
            {
                float scan = (y + (sub + .5f) * .25f - offset.Y) / scale;
                edges.Clear();
                foreach (var contour in shape.Paths)
                {
                    var a = contour.Points[^1];
                    foreach (var b in contour.Points)
                    {
                        if ((a.Y > scan) != (b.Y > scan))
                        {
                            float x = a.X + (scan - a.Y) / (b.Y - a.Y) * (b.X - a.X);
                            edges.Add((Math.Clamp(x * scale + offset.X, 0, target.Width), b.Y > a.Y ? 1 : -1));
                        }
                        a = b;
                    }
                }
                edges.Sort();
                int winding = 0;
                float left = 0;
                foreach (var (right, step) in edges)
                {
                    if (shape.Paint.EvenOdd ? (winding & 1) != 0 : winding != 0)
                        for (int x = (int)left; x < right; x++) coverage[x] += .25f * (Math.Min(x + 1, right) - Math.Max(x, left));
                    winding += step;
                    left = right;
                }
            }
            for (int x = 0; x < coverage.Length; x++)
                if (coverage[x] > 0) target.Blend(x, y, color, coverage[x] * shape.Paint.Alpha * shape.Paint.FillAlpha);
        }
    }

    private static float Number(string text)
    {
        text = text.Trim();
        if (text.EndsWith("px", StringComparison.Ordinal)) text = text[..^2];
        return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) && Math.Abs(f) <= 1_000_000
            ? f : throw new FormatException("Invalid SVG coordinate.");
    }

    private static Rgb? Color(string text)
    {
        if (text.StartsWith('#'))
        {
            if (text.Length == 4) text = $"#{text[1]}{text[1]}{text[2]}{text[2]}{text[3]}{text[3]}";
            if (text.Length == 7) return Rgb.Hex(int.Parse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }
        if (text.StartsWith("rgb(", StringComparison.Ordinal) && text.EndsWith(')'))
        {
            var values = new Numbers(text.AsSpan(4, text.Length - 5));
            return new Rgb(checked((byte)values.Read()), checked((byte)values.Read()), checked((byte)values.Read()));
        }
        return text.ToLowerInvariant() switch
        {
            "none" or "transparent" => null, "black" => Rgb.Black, "white" => Rgb.White,
            "red" => Rgb.Hex(0xff0000), "green" => Rgb.Hex(0x008000), "blue" => Rgb.Hex(0x0000ff),
            "yellow" => Rgb.Hex(0xffff00), "cyan" => Rgb.Hex(0x00ffff), "magenta" => Rgb.Hex(0xff00ff),
            _ => throw new NotSupportedException($"Unsupported SVG paint: {text}")
        };
    }

    private static Matrix3x2 Transform(string? text)
    {
        var result = Matrix3x2.Identity;
        if (text == null) return result;
        foreach (var item in text.Split(')', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            int begin = item.IndexOf('(');
            if (begin < 1) throw new FormatException("Invalid SVG transform.");
            var n = new Numbers(item.AsSpan(begin + 1));
            float a = n.Read();
            const float rad = MathF.PI / 180;
            var local = item[..begin].Trim(',', ' ') switch
            {
                "scale" => Matrix3x2.CreateScale(a, n.More ? n.Read() : a),
                "translate" => Matrix3x2.CreateTranslation(a, n.More ? n.Read() : 0),
                "rotate" => Matrix3x2.CreateRotation(a * rad, n.More ? n.Point() : default),
                "skewX" => Matrix3x2.CreateSkew(a * rad, 0),
                "skewY" => Matrix3x2.CreateSkew(0, a * rad),
                "matrix" => new Matrix3x2(a, n.Read(), n.Read(), n.Read(), n.Read(), n.Read()),
                _ => throw new NotSupportedException("Unsupported SVG transform.")
            };
            if (n.More) throw new FormatException("Too many transform arguments.");
            result = local * result;
        }
        return result;
    }

    public static VectorArt Svg(TextReader reader)
    {
        using var input = XmlReader.Create(reader, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 2_000_000
        });
        var root = XElement.Load(input);
        if (root.Name.LocalName != "svg") throw new FormatException("Expected an svg element.");
        Vector2 start = default, dimensions;
        if (root.Attribute("viewBox") is { } box)
        {
            var values = new Numbers(box.Value);
            start = values.Point(); dimensions = values.Point();
            if (values.More) throw new FormatException("Invalid SVG viewport.");
        }
        else dimensions = new(Number(root.Attribute("width")?.Value ?? "0"), Number(root.Attribute("height")?.Value ?? "0"));
        if (dimensions.X < .001f || dimensions.Y < .001f) throw new FormatException("Invalid SVG viewport.");
        var art = new VectorArt(start, dimensions);
        art.Parse(root, new Paint(Rgb.Black, null, 1, 1, 1, 1, false), Matrix3x2.Identity, 0);
        return art;
    }

    private void Parse(XElement item, Paint ink, Matrix3x2 parent, int depth)
    {
        if (depth > 64 || shapes.Count > 16384) throw new FormatException("SVG scene exceeds drawing limits.");
        var matrix = Transform(item.Attribute("transform")?.Value) * parent;
        Dictionary<string,string>? css = null;
        if (item.Attribute("style") is { } style)
        {
            css = [];
            foreach (var rule in style.Value.Split(';', StringSplitOptions.RemoveEmptyEntries))
                if (rule.IndexOf(':') is > 0 and var pos) css[rule[..pos].Trim()] = rule[(pos + 1)..].Trim();
        }
        string? Property(string name) => css?.GetValueOrDefault(name) ?? item.Attribute(name)?.Value;
        float N(string name, float fallback = 0) => Property(name) is { } text ? Number(text) : fallback;
        if (Property("display") == "none" || Property("visibility") == "hidden") return;
        if (Property("fill") is { } fill) ink = ink with { Fill = Color(fill) };
        if (Property("stroke") is { } stroke) ink = ink with { Stroke = Color(stroke) };
        ink = ink with
        {
            Width = N("stroke-width", ink.Width), Alpha = ink.Alpha * Math.Clamp(N("opacity", 1), 0, 1),
            FillAlpha = Math.Clamp(N("fill-opacity", ink.FillAlpha), 0, 1), StrokeAlpha = Math.Clamp(N("stroke-opacity", ink.StrokeAlpha), 0, 1),
            EvenOdd = Property("fill-rule") is { } ruleName ? ruleName == "evenodd" : ink.EvenOdd
        };
        Contour[] paths;
        switch (item.Name.LocalName)
        {
            case "svg" or "g":
                foreach (var child in item.Elements()) Parse(child, ink, matrix, depth + 1);
                return;
            case "title" or "desc" or "metadata" or "defs": return;
            case "path": paths = PathData(Property("d") ?? ""); break;
            case "line": paths = [new([new(N("x1"), N("y1")), new(N("x2"), N("y2"))], false)]; break;
            case "polygon" or "polyline":
                var n = new Numbers(Property("points") ?? "");
                var vertices = new List<Vector2>();
                while (n.More) vertices.Add(n.Point());
                if (vertices.Count < 2) throw new FormatException("Expected point pairs.");
                paths = [new(vertices.ToArray(), item.Name.LocalName == "polygon")];
                break;
            case "rect" or "ellipse" or "circle":
                bool box = item.Name.LocalName == "rect";
                float rx = N("rx", N("r", N("ry"))), ry = N("ry", N("r", rx));
                var half = box ? new Vector2(N("width"), N("height")) * .5f : new Vector2(rx, ry);
                if (half.X <= 0 || half.Y <= 0) return;
                var center = box ? new Vector2(N("x"), N("y")) + half : new Vector2(N("cx"), N("cy"));
                var radius = Vector2.Clamp(new(rx, ry), Vector2.Zero, half);
                var points = new Vector2[68];
                for (int i = 0; i < points.Length; i++)
                {
                    var (s,c) = MathF.SinCos((i / 17 + i % 17 / 16f) * MathF.PI / 2);
                    var sign = new Vector2(i / 17 is 1 or 2 ? -1 : 1, i / 17 >= 2 ? -1 : 1);
                    points[i] = center + sign * (half - radius) + radius * new Vector2(c,s);
                }
                paths = [new(points, true)];
                break;
            default: throw new NotSupportedException($"Unsupported SVG shape: {item.Name.LocalName}.");
        }
        foreach (var path in paths)
        for (int i = 0; i < path.Points.Length; i++)
        {
            var point = Vector2.Transform(path.Points[i], matrix);
            if (!(point.LengthSquared() < 1e18f)) throw new FormatException("Invalid transformed SVG point.");
            path.Points[i] = point;
        }
        shapes.Add(new(paths, ink with { Width = ink.Width * MathF.Sqrt(MathF.Abs(matrix.GetDeterminant())) }));
    }
}
