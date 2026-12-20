using System.Numerics;

namespace Masrah.Charts;

/// <summary>Cursor-anchored zoom and pan on a normalized plane. The Y axis points down.</summary>
public sealed class PlotView
{
    public Vector2 Center { get; private set; } = new(.5f);
    public float Zoom { get; private set; } = 1;
    private Vector2? drag;
    public Vector2 Project(Vector2 point) => (point - Center) * Zoom + new Vector2(.5f);
    public Vector2 Unproject(Vector2 point) => (point - new Vector2(.5f)) / Zoom + Center;
    public void Set(Vector2 center, float zoom)
    {
        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || !float.IsFinite(zoom)) throw new ArgumentOutOfRangeException();
        Zoom = Math.Clamp(zoom, 1, 128);
        var half = new Vector2(.5f / Zoom);
        Center = Vector2.Clamp(center, half, Vector2.One - half);
    }

    public bool Handle(InputEvent input, Rect area)
    {
        if (area.IsEmpty) return false;
        if (input is MouseInput m)
        {
            if (m.Kind == MouseKind.Release) { var moving = drag.HasValue; drag = null; return moving; }
            if (!area.Contains(m.X, m.Y)) return false;
            var uv = new Vector2((m.X - area.X + .5f) / area.Width, (m.Y - area.Y + .5f) / area.Height);
            if (m is { Kind: MouseKind.Press, Button: 0 }) drag = Unproject(uv);
            else if (m.Kind == MouseKind.Move && drag is { } anchor) Set(Center + anchor - Unproject(uv), Zoom);
            else if (m.Kind is MouseKind.WheelDown or MouseKind.WheelUp)
            {
                var point = Unproject(uv);
                var zoom = Math.Clamp(Zoom * (m.Kind == MouseKind.WheelUp ? 1.5f : 1 / 1.5f), 1, 128);
                Set(point - (uv - new Vector2(.5f)) / zoom, zoom);
            }
            else return false;
            return true;
        }
        if (input is not KeyInput { Kind: not KeyEventKind.Release } k) return false;
        float step = .1f / Zoom;
        switch (k.Key)
        {
            case ConsoleKey.Home: Set(new(.5f), 1); break;
            case ConsoleKey.OemPlus or ConsoleKey.Add: Set(Center, Zoom * 1.5f); break;
            case ConsoleKey.OemMinus or ConsoleKey.Subtract: Set(Center, Zoom / 1.5f); break;
            case ConsoleKey.LeftArrow: Set(Center - Vector2.UnitX * step, Zoom); break;
            case ConsoleKey.RightArrow: Set(Center + Vector2.UnitX * step, Zoom); break;
            case ConsoleKey.UpArrow: Set(Center - Vector2.UnitY * step, Zoom); break;
            case ConsoleKey.DownArrow: Set(Center + Vector2.UnitY * step, Zoom); break;
            default: return false;
        }
        return true;
    }
}

/// <summary>Longitude/latitude in degrees. Offline land outlines from Natural Earth, 1:110m, public domain.</summary>
public sealed class GeoMap
{
    private sealed record Coast(bool Land, Vector2[] Vertices);
    private static readonly Lazy<List<Coast>> Land = new(Load);
    private PixelSurface? layer;
    private (Vector2 Position, float Scale, Rgb Sea, Rgb Coast) cached;
    public PlotView View { get; } = new();

    public static Vector2 Normalize(Vector2 lonLat) => new((lonLat.X + 180) / 360, (90 - lonLat.Y) / 180);
    public static Vector2 Coordinates(Vector2 point) => new(point.X * 360 - 180, 90 - point.Y * 180);

    private static List<Coast> Load()
    {
        using var stream = typeof(GeoMap).Assembly.GetManifestResourceStream("Masrah.Charts.Land")!;
        using var reader = new BinaryReader(stream);
        var shapes = new List<Coast>();
        while (true)
        {
            int count = reader.ReadInt16();
            if (count == 0) return shapes;
            var points = new Vector2[Math.Abs(count)];
            for (int i = 0; i < points.Length; i++) points[i] = Normalize(new(reader.ReadInt16() / 100f, reader.ReadInt16() / 100f));
            shapes.Add(new(count > 0, points));
        }
    }

    public void Draw(Canvas canvas, Rect area, Rgb sea, Rgb land, IReadOnlyList<Node>? markers = null, string? target = null)
    {
        area = area.Intersect(canvas.Clip);
        if (area.IsEmpty) return;
        var key = (View.Center, View.Zoom, sea, land);
        if (layer?.Columns != area.Width || layer.Rows != area.Height || cached != key)
        {
            if (layer?.Columns != area.Width || layer.Rows != area.Height) layer = new(area.Width, area.Height);
            var pen = new Sketch(layer);
            var scale = new Vector2(layer.Width, layer.Height);
            var world = Land.Value;
            var scratch = new Vector2[world.Max(p => p.Vertices.Length)];
            layer.Clear(sea.ToVector());
            foreach (var ring in world)
            {
                for (int i = 0; i < ring.Vertices.Length; i++) scratch[i] = View.Project(ring.Vertices[i]) * scale;
                pen.Polygon(scratch.AsSpan(0, ring.Vertices.Length), ring.Land ? land : sea);
            }
            cached = key;
        }
        layer.Present(canvas, area.X, area.Y, sea);
        if (markers == null) return;
        for (int i = 0; i < markers.Count; i++)
        {
            var marker = markers[i];
            var p = View.Project(Normalize(marker.Position));
            if (p.X is < 0 or > 1 || p.Y is < 0 or > 1) continue;
            int x = area.X + (int)Math.Round(p.X * (area.Width - 1)), y = area.Y + (int)Math.Round(p.Y * (area.Height - 1));
            int width = canvas.Text(x, y, (canvas.Ascii ? "*" : "●") + marker.Label, marker.Color, CellStyle.Bold, area.Right - x);
            if (target != null) canvas.Register(new(x, y, width, 1), target, i);
        }
    }
}

/// <summary>Deterministic spring layout. Positions can be rendered after each Step to animate convergence.</summary>
public sealed class NetworkLayout
{
    private readonly Node[] nodes;
    private readonly (int From, int To)[] edges;
    private readonly Vector2[] force;
    public IReadOnlyList<Node> Nodes { get; }
    public int Pinned { get; set; } = -1;
    public NetworkLayout(IEnumerable<Node> vertices, IEnumerable<(int From, int To)> links)
    {
        nodes = vertices.ToArray();
        edges = links.ToArray();
        if (edges.Any(e => (uint)e.From >= nodes.Length || (uint)e.To >= nodes.Length)) throw new ArgumentException("Unknown vertex.", nameof(links));
        force = new Vector2[nodes.Length];
        Nodes = Array.AsReadOnly(nodes);
        for (int i = 0; i < nodes.Length; i++)
        {
            var (s, c) = MathF.SinCos(i * MathF.Tau / nodes.Length);
            Move(i, new Vector2(.5f) + new Vector2(c,s) * .32f);
        }
    }

    public void Move(int i, Vector2 point) => nodes[i] = nodes[i] with { Position = Vector2.Clamp(point, new(.035f), new(.965f)) };

    public void Step(float cooling = 1)
    {
        float spacing = .55f / MathF.Sqrt(Math.Max(1, nodes.Length));
        Array.Clear(force);
        for (int i = 0; i < nodes.Length; i++)
        for (int j = 0; j < i; j++)
        {
            var delta = nodes[i].Position - nodes[j].Position;
            if (delta == default) delta = new(.001f, .001f);
            var push = delta * (spacing * spacing / Math.Max(.00001f, delta.LengthSquared()));
            force[i] += push;
            force[j] -= push;
        }
        foreach (var (i,j) in edges)
        {
            var delta = nodes[i].Position - nodes[j].Position;
            var pull = delta * (delta.Length() / spacing);
            force[i] -= pull;
            force[j] += pull;
        }
        for (int i = 0; i < nodes.Length; i++)
        {
            if (i == Pinned) continue;
            var value = force[i] + (new Vector2(.5f) - nodes[i].Position) * .75f;
            Move(i, nodes[i].Position + value * (.035f * Math.Clamp(cooling, 0, 1) / Math.Max(.5f, value.Length())));
        }
    }

    public void Draw(Canvas canvas, Rect area, Rgb edge, string? target = null) => Plots.Network(canvas, area, Nodes, edges, edge, target: target);
}
