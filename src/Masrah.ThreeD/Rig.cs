using System.Numerics;

namespace Masrah.ThreeD;

public readonly record struct JointPose(Vector3 Translation, Quaternion Rotation, Vector3 Scale)
{
    public static JointPose Identity => new(Vector3.Zero, Quaternion.Identity, Vector3.One);
    public Matrix4x4 Transform => Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Translation);
    public static JointPose Mix(JointPose a, JointPose b, float amount) => new(Vector3.Lerp(a.Translation, b.Translation, amount),
        Quaternion.Slerp(a.Rotation, b.Rotation, amount), Vector3.Lerp(a.Scale, b.Scale, amount));
}

/// <summary>Parent-first rigid bones; local poses can also drive a 2D cutout rig with Z-axis rotation.</summary>
public sealed class Rig
{
    private readonly int[] parent;
    private readonly Matrix4x4[] inverseBind, world, skin;
    public Matrix4x4 this[int bone] => world[bone];

    public Rig(ReadOnlySpan<int> parents, ReadOnlySpan<JointPose> bind)
    {
        parent = parents.ToArray();
        inverseBind = new Matrix4x4[parent.Length];
        world = new Matrix4x4[parent.Length];
        skin = new Matrix4x4[parent.Length];
        for (int i = 0; i < parent.Length; i++)
            if (parent[i] < -1 || parent[i] >= i) throw new ArgumentException("Parents must precede children.", nameof(parents));
        Apply(bind);
        for (int i = 0; i < parent.Length; i++)
        {
            if (!Matrix4x4.Invert(world[i], out inverseBind[i])) throw new ArgumentException("Singular bind transform.", nameof(bind));
            skin[i] = Matrix4x4.Identity;
        }
    }

    public void Apply(ReadOnlySpan<JointPose> pose)
    {
        if (pose.Length != parent.Length) throw new ArgumentException("Expected one local pose per bone.", nameof(pose));
        for (int i = 0; i < parent.Length; i++)
        {
            world[i] = parent[i] < 0 ? pose[i].Transform : pose[i].Transform * world[parent[i]];
            skin[i] = inverseBind[i] * world[i];
        }
    }

    public void Draw(PixelSurface target, RgbImage sprite, int bone, Vector2 pivot, float opacity = 1)
    {
        var m = world[bone];
        target.Blit(sprite, Matrix3x2.CreateTranslation(-pivot) * new Matrix3x2(m.M11, m.M12, m.M21, m.M22, m.M41, m.M42), opacity);
    }

    public void Deform(Mesh bind, Mesh target, ReadOnlySpan<Weights> weights) => Deform(bind, target, weights, skin);

    internal static void Deform(Mesh bind, Mesh target, ReadOnlySpan<Weights> weights, ReadOnlySpan<Matrix4x4> skin)
    {
        if (bind == target || bind.Vertices.Length != weights.Length || target.Vertices.Length != weights.Length)
            throw new ArgumentException("Use a separate output mesh with one weight set per vertex.");
        for (int i = 0; i < weights.Length; i++)
        {
            var w = weights[i];
            float total = Vector4.Dot(w.Amount, Vector4.One);
            if (!float.IsFinite(total) || total <= 0 || Vector4.Min(w.Amount, Vector4.Zero) != Vector4.Zero ||
                (uint)w.A >= skin.Length || w.Amount.Y != 0 && (uint)w.B >= skin.Length ||
                w.Amount.Z != 0 && (uint)w.C >= skin.Length || w.Amount.W != 0 && (uint)w.D >= skin.Length)
                throw new ArgumentException("Invalid joint weights.", nameof(weights));
            var m = skin[w.A] * (w.Amount.X / total);
            if (w.Amount.Y != 0) m += skin[w.B] * (w.Amount.Y / total);
            if (w.Amount.Z != 0) m += skin[w.C] * (w.Amount.Z / total);
            if (w.Amount.W != 0) m += skin[w.D] * (w.Amount.W / total);
            var v = bind.Vertices[i];
            var normal = v.Normal;
            if (normal != Vector3.Zero && Matrix4x4.Invert(m, out var inverse))
                normal = Vector3.TransformNormal(normal, Matrix4x4.Transpose(inverse));
            target.SetVertex(i, v with { Position = Vector3.Transform(v.Position, m), Normal = normal });
        }
    }
}

public readonly record struct Weights(Vector4 Amount, int A, int B = 0, int C = 0, int D = 0);
