using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Masrah.ThreeD;

public static partial class MeshReader
{
    /// <summary>Read a GLB 2.0 container with one embedded geometry buffer.</summary>
    public static World3D Glb(ReadOnlyMemory<byte> file, int? scene = null, Func<int,RgbImage?>? texture = null)
    {
        var data = file.Span;
        if (data.Length < 28 || !data[..4].SequenceEqual("glTF"u8) || BinaryPrimitives.ReadUInt32LittleEndian(data[4..]) != 2 ||
            BinaryPrimitives.ReadUInt32LittleEndian(data[8..]) != data.Length) throw new FormatException("Invalid GLB 2.0 header.");
        string? json = null;
        ReadOnlyMemory<byte> bytes = default;
        for (int i = 12; i < data.Length;)
        {
            if (data.Length - i < 8) throw new FormatException("Truncated GLB chunk.");
            int length = BinaryPrimitives.ReadInt32LittleEndian(data[i..]);
            if (length < 0 || (length & 3) != 0 || length > data.Length - i - 8) throw new FormatException("Invalid GLB chunk length.");
            var tag = data.Slice(i + 4, 4);
            if (i == 12 && tag.SequenceEqual("JSON"u8)) json = Encoding.UTF8.GetString(data.Slice(i + 8, length));
            else if (tag.SequenceEqual("BIN\0"u8) && bytes.IsEmpty) bytes = file.Slice(i + 8, length);
            i += 8 + length;
        }
        return GltfScene(json ?? throw new FormatException("Missing JSON chunk."), bytes, scene, texture);
    }

    /// <summary>Resolve multiple geometry buffers by index. The caller owns any URI or file access.</summary>
    public static World3D GltfBuffers(string json, IReadOnlyList<ReadOnlyMemory<byte>> buffers, int? scene = null, Func<int,RgbImage?>? texture = null)
    {
        var root = JsonNode.Parse(json)!.AsObject();
        var offsets = new int[buffers.Count];
        int length = 0;
        for (int i = 0; i < buffers.Count; i++)
        {
            offsets[i] = length;
            length = checked(length + buffers[i].Length);
        }
        foreach (var node in root["bufferViews"]!.AsArray())
        {
            var view = node!.AsObject();
            int index = Int(view, "buffer"), offset = Int(view,"byteOffset"), size = Int(view,"byteLength");
            if ((uint)index >= buffers.Count || offset < 0 || size < 0 || (long)offset + size > buffers[index].Length)
                throw new FormatException("Invalid buffer view.");
            view["buffer"] = 0;
            view["byteOffset"] = offset + offsets[index];
        }
        byte[] combined = new byte[length];
        for (int i = 0; i < buffers.Count; i++) buffers[i].Span.CopyTo(combined.AsSpan(offsets[i]));
        return GltfScene(root.ToJsonString(), combined, scene, texture);
    }

    private static int Int(JsonNode node, string key, int fallback = 0) => node[key]?.GetValue<int>() ?? fallback;

    // Expand sparse overlays and normalized integer attributes once, at import.
    // Every consumer (including skinning and morphs) then uses the same validated dense reader.
    private static (string Json, byte[] Data) Expand(string json, ReadOnlySpan<byte> source)
    {
        var root = JsonNode.Parse(json)!.AsObject();
        var views = root["bufferViews"]!.AsArray();
        using var output = new MemoryStream();
        output.Write(source);
        int original = views.Count, budget = 128 * 1024 * 1024;
        int sourceLength = source.Length;
        (int Offset,int Stride) Read(JsonNode item, int rows, int bytes)
        {
            int id = Int(item,"bufferView",-1);
            if ((uint)id >= original) throw new FormatException("Invalid sparse view.");
            var view = views[id]!;
            int start = Int(view,"byteOffset"), offset = Int(item,"byteOffset"), length = Int(view,"byteLength"), stride = Int(view,"byteStride",bytes);
            if (Int(view,"buffer") != 0 || start < 0 || offset < 0 || (long)start + length > sourceLength || stride < bytes ||
                (long)offset + (rows - 1L) * stride + bytes > length) throw new FormatException("Invalid sparse stream bounds.");
            return (start + offset, stride);
        }
        static int Width(int type) => type switch { 5120 or 5121 => 1, 5122 or 5123 => 2, 5125 or 5126 => 4, _ => throw new FormatException("Unknown component type.") };
        foreach (var entry in root["accessors"]!.AsArray())
        {
            var accessor = entry!.AsObject();
            bool normalize = accessor["normalized"]?.GetValue<bool>() == true;
            if (!normalize && accessor["sparse"] == null) continue;
            int type = Int(accessor,"componentType"), count = Int(accessor,"count");
            int dimensions = accessor["type"]?.GetValue<string>() switch
            {
                "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, "MAT4" => 16,
                _ => throw new NotSupportedException("Unsupported sparse type.")
            };
            int width = Width(type), bytes = dimensions * width;
            int stride = normalize ? dimensions * 4 : bytes;
            if (count <= 0 || (long)count * stride > budget) throw new FormatException("Accessor expansion exceeds budget.");
            budget -= count * stride;
            byte[] dense = new byte[count * bytes];
            if (accessor["bufferView"] != null)
            {
                var originalView = Read(accessor, count, bytes);
                for (int i = 0; i < count; i++) source.Slice(originalView.Offset + i * originalView.Stride, bytes).CopyTo(dense.AsSpan(i * bytes));
            }
            if (accessor["sparse"] is { } sparse)
            {
                int overrides = Int(sparse,"count");
                if (overrides < 1 || overrides > count) throw new FormatException("Invalid sparse count.");
                var indices = sparse["indices"]!;
                int indexType = Int(indices,"componentType");
                var keys = Read(indices, overrides, Width(indexType));
                var values = Read(sparse["values"]!, overrides, bytes);
                int previous = -1;
                for (int i = 0; i < overrides; i++)
                {
                    var element = source[(keys.Offset + i * keys.Stride)..];
                    int key = indexType switch { 5121 => element[0], 5123 => BinaryPrimitives.ReadUInt16LittleEndian(element),
                        5125 => BinaryPrimitives.ReadInt32LittleEndian(element), _ => throw new FormatException("Expected unsigned sparse indices.") };
                    if (key <= previous || key >= count) throw new FormatException("Invalid sparse index order or range.");
                    previous = key;
                    source.Slice(values.Offset + i * values.Stride, bytes).CopyTo(dense.AsSpan(key * bytes));
                }
            }
            accessor.Remove("sparse"); accessor.Remove("normalized");
            accessor["bufferView"] = views.Count;
            accessor["byteOffset"] = 0;
            views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = output.Length, ["byteLength"] = stride * count });
            if (!normalize) output.Write(dense);
            else
            {
                accessor["componentType"] = 5126;
                using var writer = new BinaryWriter(output, Encoding.UTF8, true);
                for (int i = 0; i < dense.Length; i += width)
                    writer.Write(type switch {
                        5120 => Math.Max(-1, unchecked((sbyte)dense[i]) / 127f), 5121 => dense[i] / 255f,
                        5122 => Math.Max(-1, BinaryPrimitives.ReadInt16LittleEndian(dense.AsSpan(i)) / 32767f),
                        5123 => BinaryPrimitives.ReadUInt16LittleEndian(dense.AsSpan(i)) / 65535f,
                        _ => throw new FormatException("Expected normalized integer components.") });
            }
        }
        return (root.ToJsonString(), output.ToArray());
    }
}
