using System.Numerics;

namespace Masrah.ThreeD;

public readonly record struct Vertex(Vector3 Position, Vector2 UV = default)
{
    public Vector3 Normal { get; init; }
}
public enum Shading { Flat, Gouraud, Phong, MetallicRoughness }
public sealed record Material(Rgb Color, RgbImage? Texture = null, float Specular = 0, bool Wireframe = false)
{
    public static Material Metal(Rgb color) => new(color, Specular: .85f);
    public Shading Shading { get; init; }
    public float Reflectivity { get; init; }
    public bool CullBackfaces { get; init; }
    public float Metallic { get; init; }
    public float Roughness { get; init; } = .7f;
    public Vector3 Emission { get; init; }
    public RgbImage? MetallicRoughnessMap { get; init; }
    public RgbImage? OcclusionMap { get; init; }
    public RgbImage? EmissionMap { get; init; }
    public RgbImage? NormalMap { get; init; }
    public float NormalScale { get; init; } = 1;
    public float OcclusionStrength { get; init; } = 1;
}
public sealed class Mesh
{
    private readonly Vertex[] vertices;
    private readonly int[] indices;
    public ReadOnlySpan<Vertex> Vertices => vertices;
    public ReadOnlySpan<int> Indices => indices;
    internal void SetVertex(int index, Vertex vertex) => vertices[index] = vertex;
    public Mesh Copy() => new Mesh(vertices, indices) { Transform = Transform, Surface = Surface,
        MinimumDistance = MinimumDistance, MaximumDistance = MaximumDistance, AnimateMaterial = AnimateMaterial };
    public Func<double, Material>? AnimateMaterial { get; set; }
    public float MinimumDistance { get; set; }
    public float MaximumDistance { get; set; } = float.PositiveInfinity;
    public Matrix4x4 Transform { get; set; } = Matrix4x4.Identity;
    public Material Surface { get; set; } = new(Rgb.White);
    public Mesh(IEnumerable<Vertex> vertices, IEnumerable<int> indices)
    {
        this.vertices = vertices.ToArray();
        this.indices = indices.ToArray();
        if (this.indices.Length % 3 != 0 || this.indices.Any(i => (uint)i >= this.vertices.Length))
            throw new ArgumentException("Expected complete triangles with valid vertex indices.", nameof(indices));
    }
    public Mesh Material(Material material) { Surface = material; return this; }

    /// <summary>Area-weighted normals. Split vertices at hard edges before calling.</summary>
    public Mesh SmoothNormals()
    {
        var normals = new Vector3[vertices.Length];
        for (int i = 0; i < indices.Length; i += 3)
        {
            int a = indices[i], b = indices[i + 1], c = indices[i + 2];
            var n = Vector3.Cross(vertices[b].Position - vertices[a].Position, vertices[c].Position - vertices[a].Position);
            normals[a] += n; normals[b] += n; normals[c] += n;
        }
        for (int i = 0; i < vertices.Length; i++)
            if (normals[i].LengthSquared() > 1e-14f) vertices[i] = vertices[i] with { Normal = Vector3.Normalize(normals[i]) };
        return this;
    }
    public static Mesh Cube(float size = 1)
    {
        var v = new List<Vertex>(24);
        var indices = new List<int>(36);
        foreach (var n in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ })
        {
            var u = Vector3.Cross(Math.Abs(n.Y) > .5f ? Vector3.UnitZ : Vector3.UnitY, n);
            var w = Vector3.Cross(n, u);
            var start = v.Count;
            var r = size / 2;
            v.Add(new((n - u - w) * r, new(0, 1)));
            v.Add(new((n + u - w) * r, new(1, 1)));
            v.Add(new((n + u + w) * r, new(1, 0)));
            v.Add(new((n - u + w) * r, new(0, 0)));
            indices.AddRange([start, start + 1, start + 2, start, start + 2, start + 3]);
        }
        return new Mesh(v, indices);
    }
    public static Mesh Parametric(int columns, int rows, Func<float, float, Vector3> point)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        var stride = checked(columns + 1);
        var vertices = new Vertex[checked((rows + 1) * stride)];
        var indices = new int[checked(6 * rows * columns)];
        var k = 0;
        for (var j = 0; j <= rows; j++)
            for (var i = 0; i <= columns; i++)
            {
                var uv = new Vector2((float)i / columns, (float)j / rows);
                var n = j * stride + i;
                vertices[n] = new(point(uv.X, uv.Y), uv);
                if (i == columns || j == rows) continue;
                indices[k++] = n; indices[k++] = n + 1; indices[k++] = n + stride;
                indices[k++] = n + stride; indices[k++] = n + 1; indices[k++] = n + stride + 1;
            }
        return new(vertices, indices);
    }
    public static Mesh Sphere(float radius = 1, int slices = 20, int stacks = 12) => Parametric(slices, stacks, (u, v) =>
    {
        var (s, c) = MathF.SinCos(u * MathF.Tau);
        var (r, h) = MathF.SinCos(v * MathF.PI);
        return new Vector3(r * c, h, r * s) * radius;
    });
}
