using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json;

namespace Masrah.ThreeD;

public static partial class MeshReader
{
    private sealed record Channel(int Node, string Path, float[] Times, Vector4[] Keys, string Mode, int Weight)
    {
        public Vector4 Sample(float time)
        {
            var index = Array.BinarySearch(Times, time);
            int a = index >= 0 ? index : Math.Max(0, ~index - 1);
            int b = Mode == "STEP" ? a : Math.Min(a + 1, Times.Length - 1);
            var amount = a == b ? 0 : Math.Clamp((time - Times[a]) / (Times[b] - Times[a]), 0, 1);
            static Quaternion Q(Vector4 v) => new(v.X, v.Y, v.Z, v.W);
            if (Mode == "CUBICSPLINE")
            {
                // glTF stores [in tangent, value, out tangent] per key, in units per second.
                var dt = Times[b] - Times[a];
                var t = amount;
                var u = 1 - t;
                var result = (1 + 2*t)*u*u*Keys[3*a+1] + dt*t*u*u*Keys[3*a+2]
                    + (1 + 2*u)*t*t*Keys[3*b+1] - dt*t*t*u*Keys[3*b];
                if (Path != "rotation") return result;
                return result.LengthSquared() > 1e-12f ? Vector4.Normalize(result) : Vector4.UnitW;
            }
            if (Path != "rotation") return Vector4.Lerp(Keys[a], Keys[b], amount);
            var rotation = Quaternion.Slerp(Q(Keys[a]), Q(Keys[b]), amount);
            return new(rotation.X, rotation.Y, rotation.Z, rotation.W);
        }
    }

    private static float FloatAt(ReadOnlyMemory<byte> buffer, Accessor stream, int row, int column) =>
        BinaryPrimitives.ReadSingleLittleEndian(buffer.Span[(stream.Offset + row * stream.Stride + column * 4)..]);

    private static Action<int, float> Animator(JsonElement root, JsonElement nodes, ReadOnlyMemory<byte> buffer,
        List<(int Index, int Parent, Matrix4x4 Local)> hierarchy, List<(Mesh Mesh, int Index)> bindings, List<Action<Matrix4x4[]>> skins,
        List<Morph> morphs)
    {
        var initial = new JointPose[nodes.GetArrayLength()];
        var pose = new JointPose[initial.Length];
        var animated = new bool[initial.Length];
        var transforms = new Matrix4x4[initial.Length];
        var clips = new List<List<Channel>>();
        if (root.TryGetProperty("animations", out var animations))
        foreach (var animation in animations.EnumerateArray())
        {
            var clip = new List<Channel>();
            clips.Add(clip);
            foreach (var channel in animation.GetProperty("channels").EnumerateArray())
            {
                var target = channel.GetProperty("target");
                int node = target.GetProperty("node").GetInt32();
                var path = target.GetProperty("path").GetString();
                if (path is not ("translation" or "rotation" or "scale" or "weights")) throw new NotSupportedException("Unknown animation channel.");
                var sampler = animation.GetProperty("samplers")[channel.GetProperty("sampler").GetInt32()];
                var mode = sampler.TryGetProperty("interpolation", out var method) ? method.GetString() : "LINEAR";
                if (mode is not ("LINEAR" or "STEP" or "CUBICSPLINE")) throw new NotSupportedException("Unknown interpolation.");
                int size = path switch { "rotation" => 4, "weights" => 1, _ => 3 };
                var input = ReadAccessor(root, buffer.Length, sampler.GetProperty("input").GetInt32(), "SCALAR", 1, true);
                var output = ReadAccessor(root, buffer.Length, sampler.GetProperty("output").GetInt32(), size == 1 ? "SCALAR" : $"VEC{size}", size, true);
                int stride = mode == "CUBICSPLINE" ? 3 : 1;
                int targets = size == 1 ? morphs.Find(m => m.Node == node)?.Weights.Length ?? 0 : 1;
                if (targets == 0) continue; // another scene's weight track
                if ((long)input.Count * stride * targets != output.Count || (uint)node >= initial.Length) throw new FormatException("Invalid animation sampler.");
                var times = new float[input.Count];
                for (int i = 0; i < times.Length; i++)
                {
                    times[i] = FloatAt(buffer, input, i, 0);
                    if (!float.IsFinite(times[i]) || i > 0 && times[i] <= times[i - 1]) throw new FormatException("Expected increasing animation times.");
                }
                for (int weight = 0; weight < targets; weight++)
                {
                    var keys = new Vector4[input.Count * stride];
                    for (int i = 0; i < keys.Length; i++)
                    {
                        for (int j = 0; j < size; j++) keys[i][j] = FloatAt(buffer, output, i * targets + weight, j);
                        if (!float.IsFinite(keys[i].LengthSquared())) throw new FormatException("Non-finite animation value.");
                        if (path == "rotation" && i % stride == stride / 2)
                        {
                            if (keys[i].LengthSquared() < 1e-12f) throw new FormatException("Zero rotation quaternion.");
                            keys[i] = Vector4.Normalize(keys[i]);
                        }
                    }
                    clip.Add(new(node, path, times, keys, mode, weight));
                }
            }
        }
        foreach (var (index, _, local) in hierarchy)
        {
            if (Matrix4x4.Decompose(local, out var scale, out var rotation, out var translation)) initial[index] = new(translation, rotation, scale);
            else initial[index] = JointPose.Identity;
        }
        return (clipIndex, seconds) =>
        {
            if (clipIndex < -1 || clipIndex >= clips.Count) throw new ArgumentOutOfRangeException(nameof(clipIndex));
            Array.Clear(animated);
            initial.CopyTo(pose, 0);
            foreach (var m in morphs) m.Initial.CopyTo(m.Weights, 0);
            if (clipIndex >= 0)
                foreach (var channel in clips[clipIndex])
                {
                    var v = channel.Sample(seconds);
                    if (channel.Path == "weights")
                    {
                        foreach (var m in morphs)
                            if (m.Node == channel.Node) m.Weights[channel.Weight] = v.X;
                        continue;
                    }
                    animated[channel.Node] = true;
                    var p = pose[channel.Node];
                    pose[channel.Node] = channel.Path switch
                    {
                        "rotation" => p with { Rotation = new(v.X,v.Y,v.Z,v.W) },
                        "scale" => p with { Scale = new(v.X,v.Y,v.Z) },
                        _ => p with { Translation = new(v.X,v.Y,v.Z) }
                    };
                }
            foreach (var (index, parent, local) in hierarchy)
            {
                var value = animated[index] ? pose[index].Transform : local;
                transforms[index] = parent < 0 ? value : value * transforms[parent];
            }
            foreach (var (mesh, index) in bindings) mesh.Transform = transforms[index];
            foreach (var m in morphs) m.Apply();
            foreach (var skin in skins) skin(transforms);
        };
    }

    private sealed class Morph(int node, Mesh mesh, Vertex[][] deltas, float[] initial)
    {
        public int Node { get; } = node;
        public float[] Initial { get; } = initial;
        public float[] Weights { get; } = new float[initial.Length];
        private readonly Vertex[] basis = mesh.Vertices.ToArray();
        public void Apply()
        {
            for (int i = 0; i < basis.Length; i++)
            {
                var v = basis[i];
                var p = v.Position;
                var n = v.Normal;
                for (int j = 0; j < Weights.Length; j++)
                {
                    p += Weights[j] * deltas[j][i].Position;
                    n += Weights[j] * deltas[j][i].Normal;
                }
                mesh.SetVertex(i, v with { Position = p, Normal = n });
            }
        }
    }

    private static Morph ReadMorph(JsonElement root, ReadOnlyMemory<byte> buffer, int node, Mesh mesh, JsonElement targets, JsonElement weights)
    {
        int count = targets.GetArrayLength();
        if (count is < 1 or > 256 || (long)count * mesh.Vertices.Length > 4_000_000) throw new FormatException("Invalid morph target budget.");
        var initial = weights.ValueKind == JsonValueKind.Array ? weights.EnumerateArray().Select(w => w.GetSingle()).ToArray() : new float[count];
        if (initial.Length != count) throw new FormatException("Expected one weight per target.");
        var deltas = new Vertex[count][];
        for (int i = 0; i < count; i++)
        {
            var target = targets[i];
            deltas[i] = new Vertex[mesh.Vertices.Length];
            Accessor Stream(string attribute) => target.TryGetProperty(attribute, out var id)
                ? ReadAccessor(root, buffer.Length, id.GetInt32(), "VEC3", 3, true) : default;
            var pos = Stream("POSITION"); var norm = Stream("NORMAL");
            if (pos.Count != 0 && pos.Count != mesh.Vertices.Length || norm.Count != 0 && norm.Count != mesh.Vertices.Length)
                throw new FormatException("Morph count does not match vertices.");
            Vector3 At(Accessor a, int v) => a.Count == 0 ? default : new(FloatAt(buffer, a, v, 0), FloatAt(buffer, a, v, 1), FloatAt(buffer, a, v, 2));
            for (int j = 0; j < mesh.Vertices.Length; j++) deltas[i][j] = new(At(pos,j)) { Normal = At(norm,j) };
        }
        return new(node, mesh, deltas, initial);
    }

    private static Action<Matrix4x4[]> Skin(JsonElement root, ReadOnlyMemory<byte> buffer, int index, JsonElement attributes, Mesh mesh, Mesh bind)
    {
        var skin = root.GetProperty("skins")[index];
        int[] joints = skin.GetProperty("joints").EnumerateArray().Select(j => j.GetInt32()).ToArray();
        int nodeCount = root.GetProperty("nodes").GetArrayLength();
        if (joints.Length == 0 || joints.Any(n => (uint)n >= nodeCount)) throw new FormatException("Invalid skin node index.");
        var inverse = new Matrix4x4[joints.Length];
        var matrices = new Matrix4x4[joints.Length];
        if (skin.TryGetProperty("inverseBindMatrices", out var id))
        {
            var stream = ReadAccessor(root, buffer.Length, id.GetInt32(), "MAT4", 16, true);
            if (stream.Count != joints.Length) throw new FormatException("Expected one inverse bind matrix per joint.");
            for (int i = 0; i < inverse.Length; i++)
            for (int j = 0; j < 16; j++) inverse[i][j / 4, j % 4] = FloatAt(buffer, stream, i, j);
        }
        else Array.Fill(inverse, Matrix4x4.Identity);
        var indices = ReadAccessor(root, buffer.Length, attributes.GetProperty("JOINTS_0").GetInt32(), "VEC4", 4);
        var weights = ReadAccessor(root, buffer.Length, attributes.GetProperty("WEIGHTS_0").GetInt32(), "VEC4", 4, true);
        if (indices.Count != mesh.Vertices.Length || weights.Count != indices.Count) throw new FormatException("Invalid skin vertex count.");
        var influences = new Weights[weights.Count];
        for (int i = 0; i < influences.Length; i++)
        {
            int Joint(int j)
            {
                var data = buffer.Span[(indices.Offset + indices.Stride * i + indices.Bytes * j)..];
                int value = indices.Bytes == 1 ? data[0] : BinaryPrimitives.ReadUInt16LittleEndian(data);
                return value < joints.Length ? value : throw new FormatException("Invalid joint index.");
            }
            Vector4 amount = default;
            for (int j = 0; j < 4; j++) amount[j] = FloatAt(buffer, weights, i, j);
            influences[i] = new(amount, Joint(0), Joint(1), Joint(2), Joint(3));
        }
        mesh.Transform = Matrix4x4.Identity;
        return transforms =>
        {
            for (int i = 0; i < joints.Length; i++) matrices[i] = inverse[i] * transforms[joints[i]];
            Rig.Deform(bind, mesh, influences, matrices);
        };
    }
}
