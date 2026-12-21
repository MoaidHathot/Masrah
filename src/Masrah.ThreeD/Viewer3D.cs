using System.Numerics;

namespace Masrah.ThreeD;

/// <summary>Interactive orbit camera over an ordinary World3D. Picking uses the last completed depth pass.</summary>
public sealed class Viewer3D : Control
{
    private static readonly Rgb[] colors = [Rgb.Cyan, Rgb.Purple, Rgb.Hex(0xffad49), Rgb.Hex(0xff498c), Rgb.White];
    private Vector3 center;
    private Vector2 pan;
    private float radius = 1;
    private int lastX, lastY, color;
    private bool drag;
    public World3D World { get; } = new();
    public Mesh? Selected { get; private set; }
    public event Action<Mesh?>? Picked;
    public bool AutoRotate { get; set; } = true;
    public bool Orthographic { get; set; }
    public float Zoom { get; private set; } = 1;
    public float Yaw { get; private set; }
    public float Pitch { get; private set; }
    public Vector2 Pan => pan;
    public PixelMode Mode { get; set; }
    public override int Width => 76;
    public override int Height => 23;
    public override bool CapturesPointer => true;
    public Viewer3D(string id, params Mesh[] objects) : base(id)
    {
        World.Add(Light.Directional(-1, -1, -1, 1.25f)).Add(Light.Directional(.8f, .2f, .8f, .8f, Rgb.Purple));
        Load(objects);
    }
    public void Load(params Mesh[] objects)
    {
        World.Objects.Clear(); World.Objects.AddRange(objects);
        Selected = objects.FirstOrDefault();
        Fit();
    }
    public void Fit()
    {
        var lo = new Vector3(float.PositiveInfinity); var hi = new Vector3(float.NegativeInfinity);
        foreach (var mesh in World.Objects)
            foreach (var vertex in mesh.Vertices)
            {
                var p = Vector3.Transform(vertex.Position, mesh.Transform);
                lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p);
            }
        radius = Vector3.Distance(lo, hi) * .5f;
        if (!float.IsFinite(radius)) { center = default; radius = 1; } else center = lo * .5f + hi * .5f;
        radius = Math.Max(.001f, radius);
        Yaw = 0; Pitch = 0; pan = default; Zoom = 1;
    }
    public void Orbit(float horizontal, float vertical)
    {
        Yaw = (Yaw + horizontal) % MathF.Tau;
        Pitch = Math.Clamp(Pitch + vertical, -1.53f, 1.53f);
    }
    public void Magnify(float factor)
    {
        if (!float.IsFinite(factor) || factor <= 0) throw new ArgumentOutOfRangeException(nameof(factor));
        Zoom = Math.Clamp(Zoom * factor, .12f, 12);
    }
    private void Pick(Mesh? mesh) { Selected = mesh; Picked?.Invoke(mesh); }
    private CellPixels pitch = new(2, 4);
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (input is MouseInput m)
        {
            if (m.Kind is MouseKind.WheelUp or MouseKind.WheelDown) { Magnify(m.Kind == MouseKind.WheelUp ? 1.15f : 1 / 1.15f); return true; }
            if (Click(m)) { drag = true; moved = false; lastX = m.X; lastY = m.Y; return true; }
            if (!drag) return false;
            if (m.Kind == MouseKind.Release)
            {
                if (!moved && context.Hit) Pick(World.Pick((m.X - context.Area.X) * pitch.Width + pitch.Width / 2,
                    (m.Y - context.Area.Y) * pitch.Height + pitch.Height / 2));
                moved = drag = false; return true;
            }
            if (m.Kind != MouseKind.Move) return false;
            var dx = m.X - lastX; var dy = m.Y - lastY;
            lastX = m.X; lastY = m.Y; moved |= dx != 0 || dy != 0;
            if (moved) AutoRotate = false;
            if (m.Modifiers.HasFlag(ConsoleModifiers.Shift)) pan += new Vector2(-dx, 2 * dy) * .04f / Zoom;
            else Orbit(-dx * .044f, dy * .08f);
            return true;
        }
        if (input is not KeyInput k || k.Alt || k.Control) return false;
        var direction = k.Key switch { ConsoleKey.LeftArrow => new Vector2(-1, 0), ConsoleKey.RightArrow => new Vector2(1, 0), ConsoleKey.UpArrow => new Vector2(0, -1), ConsoleKey.DownArrow => new Vector2(0, 1), _ => default };
        if (direction != default)
        {
            AutoRotate = false;
            if (k.Shift) pan += new Vector2(-direction.X, direction.Y) * .12f / Zoom;
            else Orbit(direction.X * .14f, direction.Y * .14f);
            return true;
        }
        switch (k.Key)
        {
            case ConsoleKey.A or ConsoleKey.Spacebar: AutoRotate = !AutoRotate; break;
            case ConsoleKey.R: Fit(); break;
            case ConsoleKey.P: Orthographic = !Orthographic; break;
            case ConsoleKey.W: World.Wireframe = !World.Wireframe; break;
            case ConsoleKey.M when Selected is { } mesh: mesh.Surface = mesh.Surface with { Color = colors[++color % colors.Length] }; break;
            case ConsoleKey.L: World.Ambient = World.Ambient.X >= .52f ? new(.08f) : World.Ambient + new Vector3(.16f); break;
            case ConsoleKey.N when World.Objects.Count > 0:
                Pick(World.Objects[Selected == null ? 0 : (World.Objects.IndexOf(Selected) + 1) % World.Objects.Count]); break;
            default:
                if (k.Char is '+' or '=') Magnify(1.2f);
                else if (k.Char == '-') Magnify(1 / 1.2f);
                else return false;
                break;
        }
        return true;
    }
    private bool moved;
    public override void Draw(Frame frame, Rect area)
    {
        if (area.IsEmpty) return;
        Register(frame, area);
        frame.Semantics?.Describe(Id, Role.Image, Id, actions: SemanticAction.Adjust | SemanticAction.Click | SemanticAction.Focus, description: "Orbit, pan, zoom and pick meshes");
        if (AutoRotate && !frame.ReducedMotion && !frame.Paused) { Orbit((float)(frame.Delta.TotalSeconds * .42), 0); frame.RequestNextFrame("3D orbit"); }
        var art = frame.Artwork(area, level: Mode == PixelMode.Quadrants ? null : Quality.Cells, fallback: Mode);
        pitch = art.Samples;
        var s = art.Surface;
        var transform = Matrix4x4.CreateFromYawPitchRoll(Yaw, Pitch, 0);
        var camera = World.Camera;
        var extent = radius / Math.Min(1, s.Width / (float)s.Height);
        camera.Target = center + Vector3.Transform(new Vector3(pan, 0) * radius, transform);
        camera.Position = camera.Target + Vector3.Transform(Vector3.UnitZ, transform) * (extent * 2.35f);
        camera.Near = radius * .01f; camera.Far = extent * 8;
        camera.OrthographicHeight = Orthographic ? extent * 2.2f / Zoom : null;
        camera.FieldOfView = 2 * MathF.Atan(.53f / Zoom);
        World.Draw(s);
        art.Present();
    }
}
