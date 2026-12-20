using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace Masrah.ThreeD;

public static partial class MeshReader
{
    /// <summary>OBJ positions, texture coordinates and convex faces (including negative relative indices).</summary>
    public static Mesh Obj(TextReader source)
    {
        var xyz = new List<System.Numerics.Vector3>();
        var uv = new List<System.Numerics.Vector2>();
        var vertices = new List<Vertex>();
        var indices = new List<int>();
        static float Number(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        static int Index(string s, int count)
        {
            var n = int.Parse(s, CultureInfo.InvariantCulture);
            var i = n < 0 ? count + n : n - 1;
            return (uint)i < count ? i : throw new FormatException("OBJ index outside stream.");
        }
        while (source.ReadLine() is { } line)
        {
            var values = line.Split('#', 2)[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (values.Length == 0) continue;
            switch (values[0])
            {
                case "v" when values.Length >= 4: xyz.Add(new(Number(values[1]), Number(values[2]), Number(values[3]))); break;
                case "vt" when values.Length >= 3: uv.Add(new(Number(values[1]), 1 - Number(values[2]))); break;
                case "f" when values.Length >= 4:
                    var start = vertices.Count;
                    for (var i = 1; i < values.Length; i++)
                    {
                        var refs = values[i].Split('/');
                        var position = xyz[Index(refs[0], xyz.Count)];
                        var coord = refs.Length > 1 && refs[1] != "" ? uv[Index(refs[1], uv.Count)] : default;
                        vertices.Add(new(position, coord));
                        if (i >= 3) { indices.Add(start); indices.Add(vertices.Count - 2); indices.Add(vertices.Count - 1); }
                    }
                    break;
                case "v" or "vt" or "f": throw new FormatException("Incomplete OBJ element.");
            }
        }
        return indices.Count == 0 ? throw new FormatException("No faces in OBJ.") : new(vertices, indices);
    }

    private readonly record struct Accessor(int Offset, int Stride, int Count, int Bytes);

    /// <summary>A glTF 2.0 TRIANGLES primitive. Supply buffer 0 explicitly; never resolves URIs.
    /// Supports dense float POSITION/TEXCOORD_0 and unsigned byte, short or int indices.</summary>
    public static Mesh Gltf(string json, ReadOnlySpan<byte> buffer, int mesh = 0, int primitive = 0)
    {
        if (json.Contains("\"sparse\"") || json.Contains("\"normalized\""))
        {
            var expanded = Expand(json, buffer);
            json = expanded.Json;
            buffer = expanded.Data;
        }
        using var doc = JsonDocument.Parse(json);
        return Primitive(doc.RootElement, buffer, mesh, primitive);
    }

    private static Mesh Primitive(JsonElement root, ReadOnlySpan<byte> buffer, int mesh, int primitive)
    {
        if (root.GetProperty("asset").GetProperty("version").GetString() != "2.0") throw new NotSupportedException("Expected glTF 2.0.");
        var node = root.GetProperty("meshes")[mesh].GetProperty("primitives")[primitive];
        static int Get(JsonElement item, string name, int fallback = 0) => item.TryGetProperty(name, out var v) ? v.GetInt32() : fallback;
        if (Get(node, "mode", 4) != 4) throw new NotSupportedException("Only triangles are supported.");
        var length = buffer.Length;
        Accessor Read(int index, string type, int size) => ReadAccessor(root, length, index, type, size);
        var attributes = node.GetProperty("attributes");
        var pos = Read(Get(attributes, "POSITION", -1), "VEC3", 3);
        var tex = attributes.TryGetProperty("TEXCOORD_0", out var u) ? Read(u.GetInt32(), "VEC2", 2) : default;
        var normals = attributes.TryGetProperty("NORMAL", out var n) ? Read(n.GetInt32(), "VEC3", 3) : default;
        if (normals.Count != 0 && normals.Count != pos.Count) throw new FormatException("Normal count does not match positions.");
        if (tex.Count != 0 && tex.Count != pos.Count) throw new FormatException("UV count does not match positions.");
        var vertices = new Vertex[pos.Count];
        static float F(ReadOnlySpan<byte> data, int start) => BinaryPrimitives.ReadSingleLittleEndian(data[start..]);
        for (var i = 0; i < vertices.Length; i++)
        {
            var p = pos.Offset + i * pos.Stride;
            var t = tex.Offset + i * tex.Stride;
            var normal = normals.Offset + i * normals.Stride;
            vertices[i] = new(new(F(buffer, p), F(buffer, p + 4), F(buffer, p + 8)), tex.Count == 0 ? default : new(F(buffer, t), F(buffer, t + 4)))
            {
                Normal = normals.Count == 0 ? default : new(F(buffer, normal), F(buffer, normal + 4), F(buffer, normal + 8))
            };
        }
        if (!node.TryGetProperty("indices", out var id)) return new(vertices, Enumerable.Range(0, vertices.Length));
        var stream = Read(id.GetInt32(), "SCALAR", 1);
        var indices = new int[stream.Count];
        for (var i = 0; i < indices.Length; i++)
        {
            var data = buffer[(stream.Offset + i * stream.Stride)..];
            indices[i] = stream.Bytes switch { 1 => data[0], 2 => BinaryPrimitives.ReadUInt16LittleEndian(data), _ => checked((int)BinaryPrimitives.ReadUInt32LittleEndian(data)) };
        }
        return new(vertices, indices);
    }

    private static Accessor ReadAccessor(JsonElement root, int length, int index, string type, int size, bool floats = false)
    {
        static int Get(JsonElement item, string name, int fallback = 0) => item.TryGetProperty(name, out var v) ? v.GetInt32() : fallback;
        var a = root.GetProperty("accessors")[index];
        var v = root.GetProperty("bufferViews")[a.GetProperty("bufferView").GetInt32()];
        if (a.GetProperty("type").GetString() != type || Get(v, "buffer") != 0 || a.TryGetProperty("sparse", out _))
            throw new NotSupportedException("Expected a dense accessor in buffer 0.");
        var bytes = (Get(a, "componentType"), size) switch
        {
            (5121, 1 or 4) when !floats => 1,
            (5123, 1 or 4) when !floats => 2,
            (5125, 1) when !floats => 4,
            (5126, 2 or 3) => 4,
            (5126, 1 or 4 or 16) when floats => 4,
            _ => throw new NotSupportedException("Unsupported accessor component type.")
        };
        var start = Get(v, "byteOffset");
        var span = Get(v, "byteLength");
        var offset = Get(a, "byteOffset");
        var stride = Get(v, "byteStride", size * bytes);
        var count = Get(a, "count");
        if (count <= 0 || stride < size * bytes || start < 0 || offset < 0 || (long)start + span > length ||
            (long)(count - 1) * stride + offset + size * bytes > span) throw new FormatException("Invalid accessor bounds.");
        return new(start + offset, stride, count, bytes);
    }

    /// <summary>Instantiate every triangle primitive in a glTF scene, with parent transforms and base colors.
    /// Supply buffer zero and optionally a texture resolver; no external URIs are opened.</summary>
    public static World3D GltfScene(string json, ReadOnlyMemory<byte> buffer, int? scene = null, Func<int, RgbImage?>? texture = null)
    {
        if (json.Contains("\"sparse\"") || json.Contains("\"normalized\""))
        {
            var expanded = Expand(json, buffer.Span);
            json = expanded.Json;
            buffer = expanded.Data;
        }
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.GetProperty("asset").GetProperty("version").GetString() != "2.0") throw new NotSupportedException("Expected glTF 2.0.");
        var nodes = root.GetProperty("nodes");
        var selected = root.GetProperty("scenes")[scene ?? (root.TryGetProperty("scene", out var s) ? s.GetInt32() : 0)];
        var world = new World3D();
        var visited = new HashSet<int>();
        var hierarchy = new List<(int Index, int Parent, Matrix4x4 Local)>();
        var bindings = new List<(Mesh Mesh, int Index)>();
        var skins = new List<Action<Matrix4x4[]>>();
        var morphs = new List<Morph>();
        foreach (var item in selected.GetProperty("nodes").EnumerateArray()) Visit(item.GetInt32(), -1, Matrix4x4.Identity, 0);
        if (root.TryGetProperty("animations", out _) || skins.Count > 0 || morphs.Count > 0)
        {
            world.SampleAnimation = Animator(root, nodes, buffer, hierarchy, bindings, skins, morphs);
            world.SampleAnimation(-1, 0);
        }
        return world;

        void Visit(int index, int parentIndex, Matrix4x4 parent, int depth)
        {
            if (depth > 128 || !visited.Add(index)) throw new FormatException("Invalid node hierarchy.");
            var node = nodes[index];
            var local = Matrix4x4.Identity;
            static Vector3 V(JsonElement a) => new(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle());
            if (node.TryGetProperty("matrix", out var matrix))
            {
                if (matrix.GetArrayLength() != 16) throw new FormatException("Expected a 4x4 matrix.");
                for (int j = 0; j < 16; j++) local[j / 4, j % 4] = matrix[j].GetSingle();
            }
            else
            {
                if (node.TryGetProperty("scale", out var scale)) local = Matrix4x4.CreateScale(V(scale));
                if (node.TryGetProperty("rotation", out var r)) local *= Matrix4x4.CreateFromQuaternion(new Quaternion(V(r), r[3].GetSingle()));
                if (node.TryGetProperty("translation", out var t)) local *= Matrix4x4.CreateTranslation(V(t));
            }
            var transform = local * parent;
            hierarchy.Add((index, parentIndex, local));
            if (node.TryGetProperty("mesh", out var id))
            {
                int m = id.GetInt32(), p = 0;
                foreach (var part in root.GetProperty("meshes")[m].GetProperty("primitives").EnumerateArray())
                {
                    var mesh = Primitive(root, buffer.Span, m, p++);
                    mesh.Transform = transform;
                    var material = new Material(Rgb.White) { Shading = Shading.Phong };
                    if (part.TryGetProperty("material", out var mi))
                    {
                        var spec = root.GetProperty("materials")[mi.GetInt32()];
                        RgbImage? Map(JsonElement owner, string key) => owner.TryGetProperty(key, out var value)
                            ? texture?.Invoke(value.GetProperty("index").GetInt32()) : null;
                        material = material with
                        {
                            Shading = Shading.MetallicRoughness,
                            Metallic = 1, Roughness = 1,
                            CullBackfaces = !spec.TryGetProperty("doubleSided", out var both) || !both.GetBoolean(),
                            Emission = spec.TryGetProperty("emissiveFactor", out var emission) ? V(emission) : default,
                            EmissionMap = Map(spec, "emissiveTexture"), NormalMap = Map(spec, "normalTexture"),
                            OcclusionMap = Map(spec, "occlusionTexture"),
                            NormalScale = spec.TryGetProperty("normalTexture", out var nt) && nt.TryGetProperty("scale", out var ns) ? ns.GetSingle() : 1,
                            OcclusionStrength = spec.TryGetProperty("occlusionTexture", out var ot) && ot.TryGetProperty("strength", out var os) ? os.GetSingle() : 1
                        };
                        if (spec.TryGetProperty("pbrMetallicRoughness", out var pbr)) material = material with
                        {
                            Color = pbr.TryGetProperty("baseColorFactor", out var factor) ? Rgb.FromVector(V(factor)) : Rgb.White,
                            Metallic = pbr.TryGetProperty("metallicFactor", out var metal) ? metal.GetSingle() : 1,
                            Roughness = pbr.TryGetProperty("roughnessFactor", out var rough) ? rough.GetSingle() : 1,
                            Texture = Map(pbr, "baseColorTexture"), MetallicRoughnessMap = Map(pbr, "metallicRoughnessTexture")
                        };
                    }
                    world.Add(mesh.Material(material));
                    var morphTarget = mesh;
                    if (node.TryGetProperty("skin", out var skin))
                    {
                        morphTarget = mesh.Copy();
                        skins.Add(Skin(root, buffer, skin.GetInt32(), part.GetProperty("attributes"), mesh, morphTarget));
                    }
                    else bindings.Add((mesh, index));
                    if (part.TryGetProperty("targets", out var targets))
                    {
                        if (!node.TryGetProperty("weights", out var weights)) root.GetProperty("meshes")[m].TryGetProperty("weights", out weights);
                        var morph = ReadMorph(root, buffer, index, morphTarget, targets, weights);
                        if (morphs.Exists(other => other.Node == index && other.Initial.Length != morph.Initial.Length))
                            throw new FormatException("All primitives on a mesh must have the same morph count.");
                        morphs.Add(morph);
                    }
                }
            }
            if (node.TryGetProperty("children", out var children))
                foreach (var child in children.EnumerateArray()) Visit(child.GetInt32(), index, transform, depth + 1);
        }
    }
}
