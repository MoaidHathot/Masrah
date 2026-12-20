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
public sealed partial class World3D
{
    public Camera3D Camera { get; } = new();
    public Vector3 Ambient { get; set; } = new(.2f);
    public List<Mesh> Objects { get; } = [];
    public List<Light> Lights { get; } = [];
    public bool Wireframe { get; set; }
    private Mesh?[] hits = [];
    private int width;
    public RgbImage? EnvironmentMap { get; set; }
    public bool Skybox { get; set; }
    public float FogDensity { get; set; }
    public double Time { get; set; }
    internal Action<int, float>? SampleAnimation { get; set; }
    /// <summary>Set to a glTF animation index to sample it at Time seconds; -1 restores the bind pose.</summary>
    public int Animation { get; set; } = -1;
    /// <summary>Enable ray-tested directional shadows for small scenes. Cost scales with visible triangles.</summary>
    public bool DirectionalShadows { get; set; }
    private readonly List<(Vector3 A, Vector3 AB, Vector3 AC)> occluders = [];
    public Vector3 FogColor { get; set; } = new(.6f, .7f, .8f);
    private readonly record struct Corner(Vector4 Point, Vector2 UV, Vector3 World, Vector3 Attribute);
    private static readonly Vector4[] Planes = [new(1, 0, 0, 1), new(-1, 0, 0, 1), new(0, 1, 0, 1), new(0, -1, 0, 1), new(0, 0, 1, 0), new(0, 0, -1, 1)];
    public World3D Add(Mesh mesh) { Objects.Add(mesh); return this; }
    public World3D Add(Light light) { Lights.Add(light); return this; }
    public Mesh? Pick(int x, int y) => (uint)x < width && (uint)y < hits.Length / width ? hits[y * width + x] : null;
    public void Draw(PixelSurface surface, bool resetDepth = true)
    {
        SampleAnimation?.Invoke(Animation, (float)Time);
        width = surface.Width;
        if (hits.Length != surface.Pixels.Length) hits = new Mesh?[surface.Pixels.Length];
        else Array.Clear(hits);
        if (resetDepth) Array.Fill(surface.Depth, float.PositiveInfinity);
        var camera = Camera.Projection((float)width / surface.Height);
        if (resetDepth && Skybox && (EnvironmentMap != null || Atmosphere != null) && Matrix4x4.Invert(camera, out var inverse))
        {
            for (int y = 0; y < surface.Height; y++)
            for (int x = 0; x < width; x++)
            {
                var ray = Vector4.Transform(new Vector4(2 * (x + .5f) / width - 1, 1 - 2 * (y + .5f) / surface.Height, 1, 1), inverse);
                var direction = Vector3.Normalize(new Vector3(ray.X, ray.Y, ray.Z) / ray.W - Camera.Position);
                surface.Pixels[y * width + x] = EnvironmentMap == null ? Atmosphere!.Sky(direction) : EnvironmentColor(direction);
            }
        }
        Span<Corner> polygon = stackalloc Corner[12];
        Span<Corner> scratch = stackalloc Corner[12];
        occluders.Clear();
        if (DirectionalShadows)
        {
            foreach (var mesh in Objects)
            {
                if (!InRange(mesh)) continue;
                for (int i = 0; i < mesh.Indices.Length; i += 3)
                {
                    var a = Vector3.Transform(mesh.Vertices[mesh.Indices[i]].Position, mesh.Transform);
                    var b = Vector3.Transform(mesh.Vertices[mesh.Indices[i + 1]].Position, mesh.Transform);
                    var c = Vector3.Transform(mesh.Vertices[mesh.Indices[i + 2]].Position, mesh.Transform);
                    occluders.Add((a, b - a, c - a));
                }
            }
        }
        foreach (var obj in Objects)
        {
            if (!InRange(obj)) continue;
            if (obj.AnimateMaterial != null) obj.Surface = obj.AnimateMaterial(Time);
            var normals = default(Matrix4x4);
            if (obj.Surface.Shading != Shading.Flat && Matrix4x4.Invert(obj.Transform, out var inv)) normals = Matrix4x4.Transpose(inv);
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
                if (obj.Surface.CullBackfaces && Vector3.Dot(normal, Camera.OrthographicHeight.HasValue ? Camera.Position - Camera.Target : Camera.Position - p) <= 0) continue;
                normal = Vector3.Normalize(normal);
                polygon[0] = Project(a, p, normal, normals, camera, obj.Surface);
                polygon[1] = Project(b, q, normal, normals, camera, obj.Surface);
                polygon[2] = Project(c, r, normal, normals, camera, obj.Surface);
                var count = Clip(polygon, scratch);
                if (count < 3) continue;
                var color = obj.Surface.Shading == Shading.Flat ? Shade(obj.Surface, (p + q + r) / 3, normal) : default;
                for (var j = 1; j < count - 1; j++) Rasterize(surface, obj, polygon[0], polygon[j], polygon[j + 1], color);
            }
        }
    }
    private bool InRange(Mesh mesh)
    {
        if (mesh.MinimumDistance == 0 && float.IsPositiveInfinity(mesh.MaximumDistance)) return true;
        float distance = Vector3.Distance(Camera.Position, mesh.Transform.Translation);
        return distance >= mesh.MinimumDistance && distance < mesh.MaximumDistance;
    }

    private bool Occluded(Vector3 origin, Vector3 direction)
    {
        foreach (var (a, ab, ac) in occluders)
        {
            var p = Vector3.Cross(direction, ac);
            float det = Vector3.Dot(ab, p);
            if (MathF.Abs(det) < 1e-7f) continue;
            var t = origin - a;
            float u = Vector3.Dot(t, p) / det;
            if (u < 0 || u > 1) continue;
            var q = Vector3.Cross(t, ab);
            float v = Vector3.Dot(direction, q) / det;
            if (v >= 0 && u + v <= 1 && Vector3.Dot(ac, q) / det > .0001f) return true;
        }
        return false;
    }

    private Corner Project(Vertex vertex, Vector3 p, Vector3 face, Matrix4x4 normals, Matrix4x4 camera, Material material)
    {
        var attribute = face;
        if (material.Shading != Shading.Flat)
        {
            var n = Vector3.TransformNormal(vertex.Normal, normals);
            if (n.LengthSquared() > 1e-14f) attribute = Vector3.Normalize(n);
            if (material.Shading == Shading.Gouraud) attribute = Shade(material, p, attribute);
        }
        return new(Vector4.Transform(p, camera), vertex.UV, p, attribute);
    }

    private Vector3 EnvironmentColor(Vector3 direction) => EnvironmentMap!.Sample(
        .5f + MathF.Atan2(direction.Z, direction.X) / MathF.Tau, MathF.Acos(Math.Clamp(direction.Y, -1, 1)) / MathF.PI);

    private Vector3 Shade(Material material, Vector3 center, Vector3 n)
    {
        var eye = Vector3.Normalize(Camera.Position - (Camera.OrthographicHeight.HasValue ? Camera.Target : center));
        if (Vector3.Dot(n, eye) < 0) n = -n;
        var diffuse = Ambient;
        var specular = Vector3.Zero;
        foreach (var light in Lights)
        {
            var delta = light.Vector - center;
            var l = light.Local ? delta / Math.Max(1e-6f, delta.Length()) : -light.Vector;
            if (DirectionalShadows && !light.Local && Occluded(center, l)) continue;
            var power = light.Local ? light.Color / (1 + delta.LengthSquared()) : light.Color;
            diffuse += power * Math.Max(0, Vector3.Dot(n, l));
            if (material.Specular > 0)
                specular += power * MathF.Pow(Math.Max(0, Vector3.Dot(eye, Vector3.Reflect(-l, n))), 22) * material.Specular;
        }
        var color = diffuse * material.Color.ToVector() + specular;
        if (EnvironmentMap != null && material.Reflectivity > 0)
            color = Vector3.Lerp(color, EnvironmentColor(Vector3.Reflect(-eye, n)), Math.Min(1, material.Reflectivity));
        return color;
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
                    scratch[written++] = new(Vector4.Lerp(a.Point, b.Point, t), Vector2.Lerp(a.UV, b.UV, t),
                        Vector3.Lerp(a.World, b.World, t), Vector3.Lerp(a.Attribute, b.Attribute, t));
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
        var material = mesh.Surface;
        Vector3 tangent = default, bitangent = default;
        if (material.NormalMap != null)
        {
            var du = b.UV - a.UV;
            var dv = c.UV - a.UV;
            var determinant = du.X * dv.Y - du.Y * dv.X;
            if (Math.Abs(determinant) > 1e-9f)
            {
                tangent = ((b.World - a.World) * dv.Y - (c.World - a.World) * du.Y) / determinant;
                bitangent = ((c.World - a.World) * du.X - (b.World - a.World) * dv.X) / determinant;
            }
        }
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
                if (material.Texture != null || material.Shading != Shading.Flat || FogDensity > 0 || Atmosphere != null)
                {
                    i /= a.Point.W; j /= b.Point.W; k /= c.Point.W;
                    var sum = i + j + k;
                    var position = (i * a.World + j * b.World + k * c.World) / sum;
                    var uv = (i * a.UV + j * b.UV + k * c.UV) / sum;
                    if (material.Shading != Shading.Flat)
                    {
                        var value = (i * a.Attribute + j * b.Attribute + k * c.Attribute) / sum;
                        var normal = value.LengthSquared() > 1e-14f ? Vector3.Normalize(value) : a.Attribute;
                        color = material.Shading switch
                        {
                            Shading.Gouraud => value,
                            Shading.MetallicRoughness => PhysicallyBased(material, position, normal, uv, tangent, bitangent),
                            _ => Shade(material, position, normal)
                        };
                    }
                    if (material.Shading != Shading.MetallicRoughness && material.Texture is { } texture)
                        color *= texture.Sample(uv.X, uv.Y);
                    if (FogDensity > 0) color = Vector3.Lerp(FogColor, color, MathF.Exp(-FogDensity * Vector3.Distance(Camera.Position, position)));
                    if (Atmosphere is { } sky) color = sky.Scatter(Camera.Position, position, color);
                }
                depth[pixel] = z;
                s.Pixels[pixel] = color;
                hits[pixel] = mesh;
            }
    }
}
