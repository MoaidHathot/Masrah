using Masrah.ThreeD;
using Masrah.Testing;
using System.Buffers.Binary;
using System.Text;

namespace Masrah.Tests;

public class ViewerTests
{
    [Fact]
    public void BothStlTypesValidateCountsGeometryAndBounds()
    {
        const string text = "solid part\nfacet normal 0 0 1\nouter loop\nvertex 0 0 0\nvertex 1 0 0\nvertex 0 1 0\nendloop\nendfacet\nendsolid part";
        var binary = new byte[134]; "solid part"u8.CopyTo(binary);
        BinaryPrimitives.WriteUInt32LittleEndian(binary.AsSpan(80), 1);
        BinaryPrimitives.WriteSingleLittleEndian(binary.AsSpan(108), 1);
        BinaryPrimitives.WriteSingleLittleEndian(binary.AsSpan(124), 1);
        var a = MeshReader.Stl(Encoding.UTF8.GetBytes(text)); var b = MeshReader.Stl(binary);
        Assert.Equal(a.Vertices.ToArray(), b.Vertices.ToArray());
        Assert.Throws<InvalidDataException>(() => MeshReader.Stl(binary[..130]));
        Assert.Throws<InvalidDataException>(() => MeshReader.Stl(Encoding.UTF8.GetBytes(text.Replace("endloop", "vertex 1 2 3"))));
        BinaryPrimitives.WriteSingleLittleEndian(binary.AsSpan(124), float.NaN);
        Assert.Throws<InvalidDataException>(() => MeshReader.Stl(binary));
    }
    [Fact]
    public void ViewerOrbitsPicksAndSwitchesRenderingWhileHeld()
    {
        var cube = Mesh.Cube(); var viewer = new Viewer3D("model", cube) { AutoRotate = false };
        Mesh? picked = null; viewer.Picked += item => picked = item;
        var ui = StageTest.Create(f => f.Render(viewer)).WithSize(80, 40);
        ui.GetByRole(Role.Image).Click(); Assert.Same(cube, picked);
        ui.Drag(40, 20, 57, 23); Assert.NotEqual(0, viewer.Yaw);
        ui.Wheel(55, 12, false); Assert.True(viewer.Zoom > 1);
        ui.Type("pwm"); Assert.True(viewer.Orthographic); Assert.True(viewer.World.Wireframe);
        Assert.NotEqual(Rgb.White, cube.Surface.Color);
        ui.Type("r"); Assert.Equal(1, viewer.Zoom); ui.ExpectIdle();
    }
}
