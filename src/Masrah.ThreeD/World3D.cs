using System.Numerics;

namespace Masrah.ThreeD;

public sealed class Camera3D
{
    public Vector3 Position { get; set; } = new(0, 0, 4);
    public Vector3 Target { get; set; }
    public Vector3 Up { get; set; } = Vector3.UnitY;
    public float FieldOfView { get; set; } = MathF.PI / 3;
    public float Near { get; set; } = .05f;
    public float Far { get; set; } = 100;
    public float? OrthographicHeight { get; set; }
    public Matrix4x4 Projection(float aspect) => Matrix4x4.CreateLookAt(Position, Target, Up) * (OrthographicHeight is { } height
        ? Matrix4x4.CreateOrthographic(height * aspect, height, Near, Far)
        : Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, aspect, Near, Far));
}

public readonly record struct Light(Vector3 Vector, Vector3 Color, bool Local)
{
    public static Light Directional(float x, float y, float z, float intensity = 1, Rgb? tint = null) =>
        new(Vector3.Normalize(new(x, y, z)), (tint ?? Rgb.White).ToVector() * intensity, false);
    public static Light Point(Vector3 position, Rgb color, float intensity = 1) => new(position, color.ToVector() * intensity, true);
}

/// <summary>Right-handed, Y up. Clips in homogeneous space before perspective divide. Z is 0 (near) to 1 (far).</summary>
public sealed class World3D
{
    public Camera3D Camera { get; } = new();
    public Vector3 Ambient { get; set; } = new(.2f);
    public List<Mesh> Objects { get; } = [];
    public List<Light> Lights { get; } = [];
    public bool Wireframe { get; set; }
    private Mesh?[] hits = [];
    private int width;
    private readonly record struct Corner(Vector4 Point, Vector2 UV);
    private static readonly Vector4[] Planes = [new(1, 0, 0, 1), new(-1, 0, 0, 1), new(0, 1, 0, 1), new(0, -1, 0, 1), new(0, 0, 1, 0), new(0, 0, -1, 1)];
    public World3D Add(Mesh mesh) { Objects.Add(mesh); return this; }
    public World3D Add(Light light) { Lights.Add(light); return this; }
    public Mesh? Pick(int x, int y) => (uint)x < width && (uint)y < hits.Length / width ? hits[y * width + x] : null;
    public void Draw(PixelSurface surface, bool resetDepth = true)
    {
        width = surface.Width;
        if (hits.Length != surface.Pixels.Length) hits = new Mesh?[surface.Pixels.Length];
        else Array.Clear(hits);
        if (resetDepth) Array.Fill(surface.Depth, float.PositiveInfinity);
        var camera = Camera.Projection((float)width / surface.Height);
        Span<Corner> polygon = stackalloc Corner[12];
        Span<Corner> scratch = stackalloc Corner[12];
        foreach (var obj in Objects)
        {
            var vertices = obj.Vertices;
            var indices = obj.Indices;
            for (var i = 0; i < indices.Length; i += 3)
            {
                var a = vertices[indices[i]];
                var b = vertices[indices[i + 1]];
                var c = vertices[indices[i + 2]];
                var p = Vector3.Transform(a.Position, obj.Transform);
                var q = Vector3.Transform(b.Position, obj.Transform);
                var r = Vector3.Transform(c.Position, obj.Transform);
                var normal = Vector3.Cross(q - p, r - p);
                if (normal.LengthSquared() < 1e-14f) continue;
                polygon[0] = new(Vector4.Transform(p, camera), a.UV);
                polygon[1] = new(Vector4.Transform(q, camera), b.UV);
                polygon[2] = new(Vector4.Transform(r, camera), c.UV);
                var count = Clip(polygon, scratch);
                if (count < 3) continue;
                var color = Shade(obj.Surface, (p + q + r) / 3, Vector3.Normalize(normal));
                for (var j = 1; j < count - 1; j++) Rasterize(surface, obj, polygon[0], polygon[j], polygon[j + 1], color);
            }
        }
    }
    private Vector3 Shade(Material material, Vector3 center, Vector3 n)
    {
        var eye = Vector3.Normalize(Camera.Position - center);
        if (Vector3.Dot(n, eye) < 0) n = -n;
        var diffuse = Ambient;
        var specular = Vector3.Zero;
        foreach (var light in Lights)
        {
            var delta = light.Vector - center;
            var l = light.Local ? delta / Math.Max(1e-6f, delta.Length()) : -light.Vector;
            var power = light.Local ? light.Color / (1 + delta.LengthSquared()) : light.Color;
            diffuse += power * Math.Max(0, Vector3.Dot(n, l));
            if (material.Specular > 0)
                specular += power * MathF.Pow(Math.Max(0, Vector3.Dot(eye, Vector3.Reflect(-l, n))), 22) * material.Specular;
        }
        return diffuse * material.Color.ToVector() + specular;
    }
    private static int Clip(Span<Corner> polygon, Span<Corner> scratch)
    {
        var count = 3;
        foreach (var plane in Planes)
        {
            var a = polygon[count - 1];
            var da = Vector4.Dot(plane, a.Point);
            var written = 0;
            for (var i = 0; i < count; i++)
            {
                var b = polygon[i];
                var db = Vector4.Dot(plane, b.Point);
                if (da < 0 != db < 0)
                {
                    var t = da / (da - db);
                    scratch[written++] = new(Vector4.Lerp(a.Point, b.Point, t), Vector2.Lerp(a.UV, b.UV, t));
                }
                if (db >= 0) scratch[written++] = b;
                (a, da) = (b, db);
            }
            if (written < 3) return 0;
            count = written;
            scratch[..count].CopyTo(polygon);
        }
        return count;
    }
    private static Vector3 Screen(Vector4 p, PixelSurface surface) => new(
        (1 + p.X / p.W) * surface.Width / 2, (1 - p.Y / p.W) * surface.Height / 2, p.Z / p.W);
    private static float Edge(Vector3 a, Vector3 b, float x, float y) => (x - a.X) * (b.Y - a.Y) - (y - a.Y) * (b.X - a.X);
    private static bool TopLeft(Vector3 a, Vector3 b) => a.Y < b.Y || a.Y == b.Y && a.X > b.X;
    private void Rasterize(PixelSurface s, Mesh mesh, Corner a, Corner b, Corner c, Vector3 tint)
    {
        var u = Screen(a.Point, s);
        var v = Screen(b.Point, s);
        var w = Screen(c.Point, s);
        var area = Edge(u, v, w.X, w.Y);
        if (Math.Abs(area) < .00001f || !float.IsFinite(area)) return;
        if (area < 0) { (v, w) = (w, v); (b, c) = (c, b); area = -area; }
        var from = Vector3.Max(Vector3.Zero, Vector3.Min(u, Vector3.Min(v, w)));
        var to = Vector3.Min(new(s.Width, s.Height, 1), Vector3.Max(u, Vector3.Max(v, w)));
        var wire = Wireframe || mesh.Surface.Wireframe;
        var depth = s.Depth;
        for (var y = (int)from.Y; y < to.Y; y++)
            for (var x = (int)from.X; x < to.X; x++)
            {
                var i = Edge(v, w, x + .5f, y + .5f);
                var j = Edge(w, u, x + .5f, y + .5f);
                var k = Edge(u, v, x + .5f, y + .5f);
                if (i < 0 || j < 0 || k < 0 || i == 0 && !TopLeft(v, w) || j == 0 && !TopLeft(w, u) || k == 0 && !TopLeft(u, v)) continue;
                if (wire && i > Vector3.Distance(v, w) && j > Vector3.Distance(w, u) && k > Vector3.Distance(u, v)) continue;
                var z = (u.Z * i + v.Z * j + w.Z * k) / area;
                var pixel = y * s.Width + x;
                if (z >= depth[pixel]) continue;
                var color = tint;
                if (mesh.Surface.Texture is { } texture)
                {
                    i /= a.Point.W; j /= b.Point.W; k /= c.Point.W;
                    var uv = (i * a.UV + j * b.UV + k * c.UV) / (i + j + k);
                    color *= texture.Sample(uv.X, uv.Y);
                }
                depth[pixel] = z;
                s.Pixels[pixel] = color;
                hits[pixel] = mesh;
            }
    }
}
