using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Masrah.Creative;
using Masrah.ThreeD;

namespace Masrah.Tests;

public sealed class AssetTests
{
    [Fact]
    public void SvgWindingTransformAndSubpixelEdgesSurviveResize()
    {
        var art = VectorArt.Svg(new StringReader("""
            <svg viewBox="0 0 20 20"><g transform="translate(2 2) scale(2)" style="fill:#f40;fill-rule:evenodd">
                <path d="M0 0H8v8H0z M2 2h4v4h-4z"/>
                <path fill="none" stroke="white" stroke-width=".5" d="M0 0q2-1 4 0t4 0 C8 2 9 2 8 4S8 7 8 8"/>
            </g></svg>
            """));
        foreach (int scale in new[] { 1, 3 })
        {
            var image = new PixelSurface(10 * scale, 5 * scale);
            art.Draw(image);
            Assert.Equal(1, image.Row(4 * scale)[4 * scale].X);
            Assert.Equal(Vector3.Zero, image.Row(9 * scale)[9 * scale]);
            Assert.Contains(image.Pixels, v => v.Z is > 0 and < 1);
        }
    }

    [Fact]
    public void SvgArcsHaveAClosedInteriorAndRejectInvalidCommands()
    {
        var image = new PixelSurface(10,5);
        var art = VectorArt.Svg(new StringReader("<svg width='20px' height='20px'><path fill='#0ff' d='M2 10 A8 8 0 0 1 18 10 a8 8 0 0 1-16 0z'/></svg>"));
        art.Draw(image);
        Assert.Equal(new Vector3(0,1,1), image.Row(10)[10]);
        Assert.Equal(Vector3.Zero, image.Row(0)[0]);
        Assert.Throws<FormatException>(() => VectorArt.Svg(new StringReader("<svg width='4' height='4'><path d='M1 2z1'/></svg>")));
    }

    [Fact]
    public void SparsePositionsAndNormalizedUvsCanBeReadFromGlb()
    {
        const string json = """
            {"asset":{"version":"2.0"},"scenes":[{"nodes":[0]}],"nodes":[{"mesh":0}],
             "meshes":[{"primitives":[{"attributes":{"POSITION":0,"TEXCOORD_0":1}}]}],
             "bufferViews":[{"byteLength":1},{"byteOffset":4,"byteLength":12},{"byteOffset":16,"byteLength":6}],
             "accessors":[{"type":"VEC3","count":3,"componentType":5126,"sparse":{"count":1,
                "indices":{"bufferView":0,"componentType":5121},"values":{"bufferView":1}}},
                {"type":"VEC2","count":3,"componentType":5121,"normalized":true,"bufferView":2}]}
            """;
        var payload = Encoding.UTF8.GetBytes(json.PadRight((json.Length+3)/4*4));
        var glb = new byte[28 + payload.Length + 24];
        void Put(int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(glb.AsSpan(offset),value);
        "glTF"u8.CopyTo(glb); Put(4,2); Put(8,glb.Length); Put(12,payload.Length);
        "JSON"u8.CopyTo(glb.AsSpan(16)); payload.CopyTo(glb,20);
        int start = glb.Length - 24;
        Put(start - 8,24); "BIN\0"u8.CopyTo(glb.AsSpan(start - 4));
        glb[start] = 1;
        BinaryPrimitives.WriteSingleLittleEndian(glb.AsSpan(start + 4), 7);
        glb[start + 18] = 255;
        var mesh = Assert.Single(MeshReader.Glb(glb).Objects);
        Assert.Equal(new Vector3(7,0,0),mesh.Vertices[1].Position);
        Assert.Equal(Vector2.UnitX,mesh.Vertices[1].UV);
        glb[start] = 3;
        Assert.Throws<FormatException>(() => MeshReader.Glb(glb));
        Assert.Throws<FormatException>(() => MeshReader.Glb(glb.AsMemory(0,glb.Length-1)));
    }

    [Fact]
    public void CubicMorphUsesTimeScaledTangentsAndRestoresNodeWeights()
    {
        const string json = """
            {"asset":{"version":"2.0"},"scenes":[{"nodes":[0]}],"nodes":[{"mesh":0,"weights":[0.25]}],
             "meshes":[{"primitives":[{"attributes":{"POSITION":0},"targets":[{"POSITION":1}]}]}],
             "bufferViews":[{"byteLength":104}],"accessors":[
              {"type":"VEC3","componentType":5126,"count":3,"bufferView":0},
              {"type":"VEC3","componentType":5126,"count":3,"bufferView":0,"byteOffset":36},
              {"type":"SCALAR","componentType":5126,"count":2,"bufferView":0,"byteOffset":72},
              {"type":"SCALAR","componentType":5126,"count":6,"bufferView":0,"byteOffset":80}],
             "animations":[{"channels":[{"target":{"node":0,"path":"weights"},"sampler":0}],
              "samplers":[{"input":2,"output":3,"interpolation":"CUBICSPLINE"}]}]}
            """;
        byte[] buffer = new byte[104];
        foreach (int index in new[]{36,88,96}) BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(index),1);
        BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(76),2);
        var world = MeshReader.GltfScene(json,buffer);
        var mesh = Assert.Single(world.Objects);
        Assert.Equal(.25f,mesh.Vertices[0].Position.X);
        world.Animation=0; world.Time=1; world.Draw(new PixelSurface(10,5));
        Assert.Equal(.75f,mesh.Vertices[0].Position.X);
        world.Animation=-1; world.Draw(new PixelSurface(10,5));
        Assert.Equal(.25f,mesh.Vertices[0].Position.X);
    }

    [Fact]
    public void RoughnessAndAtmosphereAffectShadingWithoutChangingDepth()
    {
        var material = new Material(Rgb.White) { Shading = Shading.MetallicRoughness, Metallic = .9f, Roughness = .2f };
        var cube = Mesh.Cube().Material(material);
        var world = new World3D().Add(cube).Add(Light.Directional(0,0,-1));
        var image = new PixelSurface(30,15);
        world.Draw(image);
        var sharp = image.Row(30)[30];
        var z = image.Depth[1830];
        cube.Surface = material with { Roughness = 1 };
        world.Skybox = true;
        world.Atmosphere = new Atmosphere();
        world.Draw(image);
        Assert.NotEqual(sharp,image.Row(30)[30]);
        Assert.Equal(z,image.Depth[1830]);
        Assert.NotEqual(Vector3.Zero,image.Row(0)[0]);
        Assert.All(image.Pixels,p=>Assert.True(float.IsFinite(p.LengthSquared())));
    }
}
