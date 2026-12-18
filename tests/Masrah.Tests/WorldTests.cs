using System.Numerics;
using Masrah.ThreeD;

namespace Masrah.Tests;

public class WorldTests
{
    [Fact]
    public void MeshReadersRespectRelativeIndicesStrideAndViewBounds()
    {
        var quad = MeshReader.Obj(new StringReader("v 0 0 0\nv 1 0 0\nv 1 1 0\nv 0 1 0\nf -4 -3 -2 -1"));
        Assert.Equal(6, quad.Indices.Length);
        var bytes = new byte[48];
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(16), 2f);
        const string json = """
        {"asset":{"version":"2.0"},"meshes":[{"primitives":[{"attributes":{"POSITION":0}}]}],
         "bufferViews":[{"buffer":0,"byteLength":48,"byteStride":16}],
         "accessors":[{"bufferView":0,"type":"VEC3","count":3,"componentType":5126}]}
        """;
        Assert.Equal(2f, MeshReader.Gltf(json, bytes).Vertices[1].Position.X);
        Assert.Throws<FormatException>(() => MeshReader.Gltf(json, bytes[..36]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PickingDepthClippingAndTextureAreIndependentOfSubmissionOrder(bool ortho)
    {
        var world = new World3D { Ambient = Vector3.One };
        if (ortho) world.Camera.OrthographicHeight = 4;
        var far = Mesh.Cube(2);
        var near = Mesh.Cube().Material(new Material(Rgb.White, new RgbImage(1, 1, [255, 0, 0])));
        near.Transform = Matrix4x4.CreateTranslation(0, 0, 2);
        var behind = Mesh.Cube();
        behind.Transform = Matrix4x4.CreateTranslation(0, 0, 8);
        var s = new PixelSurface(40, 20);
        world.Add(near).Add(far).Add(behind).Draw(s);
        Assert.Same(near, world.Pick(40, 40));
        Assert.Equal(Vector3.UnitX, s.Row(40)[40]);
        world.Objects.Reverse();
        world.Draw(s);
        Assert.Same(near, world.Pick(40, 40));
        Assert.Null(world.Pick(0, 0));
        world.Camera.Near = 2.6f;
        world.Draw(s);
        Assert.Same(far, world.Pick(40, 40));
    }
}
