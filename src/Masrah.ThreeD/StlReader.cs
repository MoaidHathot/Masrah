using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Masrah.ThreeD;

public static partial class MeshReader
{
    /// <summary>Read ASCII or little-endian binary STL. Normals are recomputed from transformed geometry.</summary>
    public static Mesh Stl(ReadOnlySpan<byte> bytes, int maxTriangles = 250000)
    {
        if (maxTriangles is < 1 or > 1000000) throw new ArgumentOutOfRangeException(nameof(maxTriangles));
        if (bytes.Length > 128 * 1024 * 1024) throw new InvalidDataException("STL exceeds 128 MiB.");
        // The binary header is arbitrary and may itself start with 'solid'.
        if (bytes.Length >= 84)
        {
            var count = BinaryPrimitives.ReadUInt32LittleEndian(bytes[80..]);
            if (84L + count * 50L == bytes.Length)
            {
                if (count == 0 || count > maxTriangles) throw new InvalidDataException("Invalid STL triangle count.");
                var vertices = new Vertex[count * 3];
                for (var i = 0; i < vertices.Length; i++)
                {
                    var p = bytes[(96 + 50 * (i / 3) + 12 * (i % 3))..];
                    vertices[i] = Point(BinaryPrimitives.ReadSingleLittleEndian(p), BinaryPrimitives.ReadSingleLittleEndian(p[4..]), BinaryPrimitives.ReadSingleLittleEndian(p[8..]));
                }
                return new Mesh(vertices, Enumerable.Range(0, vertices.Length));
            }
        }
        if (bytes.StartsWith(Encoding.UTF8.Preamble)) bytes = bytes[Encoding.UTF8.Preamble.Length..];
        var data = new List<Vertex>();
        var state = 0;
        static float Number(string x) => float.Parse(x, NumberStyles.Float, CultureInfo.InvariantCulture);
        while (!bytes.IsEmpty)
        {
            var end = bytes.IndexOfAny((byte)'\n', (byte)'\r');
            if (end < 0) end = bytes.Length;
            if (end > 8192) throw new InvalidDataException("Invalid STL line.");
            var line = Encoding.UTF8.GetString(bytes[..end]).Trim();
            bytes = bytes[Math.Min(end + 1, bytes.Length)..];
            if (line.Length == 0) continue;
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            switch (state, parts[0].ToLowerInvariant())
            {
                case (0, "solid"): state = 1; break;
                case (1, "facet") when parts.Length == 5 && parts[1].Equals("normal", StringComparison.OrdinalIgnoreCase):
                    if (data.Count >= maxTriangles * 3) throw new InvalidDataException("STL triangle budget exceeded.");
                    _ = Point(Number(parts[2]), Number(parts[3]), Number(parts[4])); state = 2; break;
                case (2, "outer") when parts.Length == 2 && parts[1].Equals("loop", StringComparison.OrdinalIgnoreCase): state = 3; break;
                case (3 or 4 or 5, "vertex") when parts.Length == 4:
                    data.Add(Point(Number(parts[1]), Number(parts[2]), Number(parts[3]))); state++; break;
                case (6, "endloop"): state = 7; break;
                case (7, "endfacet"): state = 1; break;
                case (1, "endsolid"): state = 0; break;
                default: throw new InvalidDataException("Expected complete STL triangle facets.");
            }
        }
        if (state != 0 || data.Count == 0) throw new InvalidDataException("Incomplete or empty STL.");
        return new Mesh(data, Enumerable.Range(0, data.Count));
    }
    private static Vertex Point(float x, float y, float z)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) throw new InvalidDataException("Non-finite vertex.");
        return new Vertex(new Vector3(x, y, z));
    }
    public static Mesh LoadStl(string file, int maxTriangles = 250000)
    {
        using var input = File.OpenRead(file);
        if (input.Length > 128 * 1024 * 1024) throw new InvalidDataException("STL exceeds 128 MiB.");
        var bytes = new byte[(int)input.Length]; input.ReadExactly(bytes); return Stl(bytes, maxTriangles);
    }
}
