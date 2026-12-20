using System.Globalization;
using System.Numerics;

namespace Masrah.Creative;

public sealed partial class VectorArt
{
    private sealed record Contour(Vector2[] Points, bool Closed);

    // The sign of the next number may be the only separator in an SVG path.
    private ref struct Numbers(ReadOnlySpan<char> text)
    {
        private ReadOnlySpan<char> rest = text;
        public bool More
        {
            get
            {
                while (!rest.IsEmpty && (char.IsWhiteSpace(rest[0]) || rest[0] == ',')) rest = rest[1..];
                return !rest.IsEmpty;
            }
        }
        public char Command()
        {
            if (!More || !char.IsAsciiLetter(rest[0])) return default;
            var ch = rest[0];
            rest = rest[1..];
            return ch;
        }
        public bool Flag()
        {
            if (!More || rest[0] is not ('0' or '1')) throw new FormatException("Expected an SVG arc flag.");
            bool flag = rest[0] == '1';
            rest = rest[1..];
            return flag;
        }
        public float Read()
        {
            if (!More) throw new FormatException("Missing SVG coordinate.");
            int i = rest[0] is '+' or '-' ? 1 : 0;
            while (i < rest.Length && char.IsAsciiDigit(rest[i])) i++;
            if (i < rest.Length && rest[i] == '.')
            {
                i++;
                while (i < rest.Length && char.IsAsciiDigit(rest[i])) i++;
            }
            if (i < rest.Length && rest[i] is 'e' or 'E')
            {
                i++;
                if (i < rest.Length && rest[i] is '+' or '-') i++;
                while (i < rest.Length && char.IsAsciiDigit(rest[i])) i++;
            }
            if (!float.TryParse(rest[..i], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) || !(MathF.Abs(n) <= 1_000_000))
                throw new FormatException("Invalid SVG coordinate.");
            rest = rest[i..];
            return n;
        }
        public Vector2 Point(Vector2 origin = default) => new Vector2(Read(), Read()) + origin;
    }

    private static Contour[] PathData(string data)
    {
        var values = new Numbers(data);
        var contours = new List<Contour>();
        var points = new List<Vector2>();
        Vector2 here = default, start = default, control = default;
        char command = default, previous = default;
        int count = 0;
        void Add(Vector2 point)
        {
            if (++count > 250_000 || !float.IsFinite(point.LengthSquared())) throw new FormatException("Invalid or excessively complex SVG path.");
            points.Add(point);
        }
        void Finish(bool close)
        {
            if (points.Count > 1) contours.Add(new(points.ToArray(), close));
            points.Clear();
        }
        while (values.More)
        {
            var letter = values.Command();
            if (letter != default) command = letter;
            var op = char.ToUpperInvariant(command);
            var relative = char.IsAsciiLetterLower(command) ? here : Vector2.Zero;
            if (previous == default && op != 'M') throw new FormatException("A path must begin with moveto.");
            if (points.Count == 0 && op is not ('M' or 'Z')) Add(here);
            switch (op)
            {
                case 'M':
                    Finish(false);
                    Add(start = here = values.Point(relative));
                    command = command == 'm' ? 'l' : 'L';
                    break;
                case 'Z': Finish(true); here = start; command = default; break;
                case 'L': Add(here = values.Point(relative)); break;
                case 'H': here.X = values.Read() + relative.X; Add(here); break;
                case 'V': here.Y = values.Read() + relative.Y; Add(here); break;
                case 'C' or 'S' or 'Q' or 'T':
                {
                    bool cubic = op is 'C' or 'S';
                    bool reflect = cubic ? previous is 'C' or 'S' : previous is 'Q' or 'T';
                    var a = op is 'S' or 'T' ? reflect ? 2 * here - control : here : values.Point(relative);
                    control = cubic ? values.Point(relative) : a;
                    var end = values.Point(relative);
                    for (int i = 1; i <= 24; i++)
                    {
                        float t = i / 24f, u = 1 - t;
                        Add(cubic ? u*u*u*here + 3*u*u*t*a + 3*u*t*t*control + t*t*t*end : u*u*here + 2*u*t*a + t*t*end);
                    }
                    here = end;
                    break;
                }
                case 'A':
                {
                    var radii = Vector2.Abs(values.Point());
                    float rotation = values.Read() * MathF.PI / 180;
                    bool large = values.Flag(), clockwise = values.Flag();
                    var end = values.Point(relative);
                    if (end != here && radii.X > 0 && radii.Y > 0) Arc(here, end, radii, rotation, large, clockwise, Add);
                    Add(here = end);
                    break;
                }
                default: throw new FormatException("Unexpected SVG path command.");
            }
            previous = op;
        }
        Finish(false);
        return contours.ToArray();
    }

    // Convert SVG endpoint arcs to a unit circle, correcting undersized radii.
    private static void Arc(Vector2 a, Vector2 b, Vector2 radii, float angle, bool large, bool clockwise, Action<Vector2> add)
    {
        var delta = Vector2.Transform((a - b) / 2, Matrix3x2.CreateRotation(-angle)) / radii;
        var length = delta.Length();
        if (!float.IsFinite(length) || length <= 0) throw new FormatException("Invalid SVG arc.");
        if (length > 1) { radii *= length; delta /= length; }
        var center = new Vector2(-delta.Y, delta.X) * (large == clockwise ? -1 : 1)
            * MathF.Sqrt(Math.Max(0, 1 / delta.LengthSquared() - 1));
        float from = MathF.Atan2(delta.Y - center.Y, delta.X - center.X);
        float sweep = MathF.Atan2(-delta.Y - center.Y, -delta.X - center.X) - from;
        if (clockwise && sweep < 0) sweep += MathF.Tau;
        if (!clockwise && sweep > 0) sweep -= MathF.Tau;
        int steps = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(sweep) * 12));
        var rotation = Matrix3x2.CreateRotation(angle);
        for (int i = 1; i < steps; i++)
        {
            var (s,c) = MathF.SinCos(from + sweep * i / steps);
            add((a + b) / 2 + Vector2.Transform((new Vector2(c,s) + center) * radii, rotation));
        }
    }
}
