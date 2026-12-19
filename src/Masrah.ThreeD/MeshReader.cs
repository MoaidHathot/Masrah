using System.Buffers.Binary;
using System.Globalization;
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
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.GetProperty("asset").GetProperty("version").GetString() != "2.0") throw new NotSupportedException("Expected glTF 2.0.");
        var node = root.GetProperty("meshes")[mesh].GetProperty("primitives")[primitive];
        static int Get(JsonElement item, string name, int fallback = 0) => item.TryGetProperty(name, out var v) ? v.GetInt32() : fallback;
        if (Get(node, "mode", 4) != 4) throw new NotSupportedException("Only triangles are supported.");
        var length = buffer.Length;
        Accessor Read(int index, string type, int size)
        {
            var a = root.GetProperty("accessors")[index];
            var v = root.GetProperty("bufferViews")[a.GetProperty("bufferView").GetInt32()];
            if (a.GetProperty("type").GetString() != type || Get(v, "buffer") != 0 || a.TryGetProperty("sparse", out _))
                throw new NotSupportedException("Expected a dense accessor in buffer 0.");
            var bytes = (Get(a, "componentType"), size) switch
            {
                (5121, 1) => 1,
                (5123, 1) => 2,
                (5125, 1) => 4,
                (5126, 2 or 3) => 4,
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
        var attributes = node.GetProperty("attributes");
        var pos = Read(Get(attributes, "POSITION", -1), "VEC3", 3);
        var tex = attributes.TryGetProperty("TEXCOORD_0", out var u) ? Read(u.GetInt32(), "VEC2", 2) : default;
        if (tex.Count != 0 && tex.Count != pos.Count) throw new FormatException("UV count does not match positions.");
        var vertices = new Vertex[pos.Count];
        static float F(ReadOnlySpan<byte> data, int start) => BinaryPrimitives.ReadSingleLittleEndian(data[start..]);
        for (var i = 0; i < vertices.Length; i++)
        {
            var p = pos.Offset + i * pos.Stride;
            var t = tex.Offset + i * tex.Stride;
            vertices[i] = new(new(F(buffer, p), F(buffer, p + 4), F(buffer, p + 8)), tex.Count == 0 ? default : new(F(buffer, t), F(buffer, t + 4)));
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
}
