using System.Numerics;
using Masrah.Charts;
using Masrah.Creative;
using Masrah.Testing;
using Masrah.ThreeD;

namespace Masrah.Tests;

public class VisualizationTests
{
    [Fact]
    public void GeographicMarkersUseTheZoomedProjectionAndKeepTheirIdentity()
    {
        var map = new GeoMap();
        var a = new Canvas(80,20);
        var marker = new Node("Acre", new(35,33), Rgb.White);
        var center = GeoMap.Normalize(marker.Position);
        map.View.Set(center, 4);
        map.Draw(a, a.Bounds, Rgb.Black, Rgb.Cyan, [marker], "port");
        var spot = Assert.Single(a.Hotspots);
        Assert.Equal("port", a.HitTest(spot.Area.X, spot.Area.Y, out var index));
        Assert.Equal(0,index);
        Assert.InRange(spot.Area.X,39,40);
        var before = map.View.Unproject(new(.5f));
        map.View.Handle(new KeyInput(ConsoleKey.RightArrow),a.Bounds);
        Assert.True(map.View.Unproject(new(.5f)).X > before.X);
        Assert.Contains(a.Cells, c => c.Background != default && c.Foreground != Rgb.White);
    }

    [Fact]
    public void FinancialViewerAggregatesExtremaAndTracksSelection()
    {
        var quotes = Enumerable.Range(0,120).Select(i => new Quote(DateTimeOffset.UnixEpoch.AddHours(i),
            new Candle(i,i == 0 ? 500 : i+2,i-1,i+1), 100)).ToList();
        var a = new Canvas(70,15);
        var market = new MarketChart(quotes);
        market.Handle(new KeyInput(ConsoleKey.LeftArrow),a.Bounds);
        market.Draw(a,a.Bounds,Themes.Aurora);
        Assert.Equal(118,market.Selected);
        Assert.Contains("H 120",a.ToPlainText());
        Assert.Contains(a.Row(1).ToArray(), c=>c.Glyph == '│');
        market.Handle(new KeyInput(ConsoleKey.UpArrow),a.Bounds);
        market.Handle(new KeyInput(ConsoleKey.PageUp),a.Bounds);
        Assert.Equal(58,market.Selected);
        market.Handle(new KeyInput(ConsoleKey.Home),a.Bounds);
        Assert.Equal(119,market.Selected);
    }

    [Fact]
    public void ForceLayoutKeepsPinnedNodeStillAndAllNodesInBounds()
    {
        var graph = new NetworkLayout(Enumerable.Range(0,12).Select(i=>new Node(i.ToString(),default,Rgb.White)),
            Enumerable.Range(1,11).Select(i=>(0,i))) { Pinned = 0 };
        graph.Move(0, new(.25f,.75f));
        for (int i = 0; i < 50; i++) graph.Step();
        Assert.Equal(new Vector2(.25f,.75f), graph.Nodes[0].Position);
        Assert.All(graph.Nodes,n=>Assert.Equal(n.Position,Vector2.Clamp(n.Position,Vector2.Zero,Vector2.One)));
    }

    [Fact]
    public void SkinningRespectsBindPoseAndDistanceThresholds()
    {
        var bind = Mesh.Cube();
        var animated = bind.Copy();
        var joint = JointPose.Identity with { Translation = Vector3.UnitY };
        var rig = new Rig([-1, 0], [JointPose.Identity, joint]);
        rig.Apply([JointPose.Identity with { Translation = Vector3.UnitX }, joint]);
        rig.Deform(bind, animated, Enumerable.Repeat(new Weights(Vector4.UnitX, 1), bind.Vertices.Length).ToArray());
        Assert.Equal(bind.Vertices[0].Position + Vector3.UnitX, animated.Vertices[0].Position);
        var world = new World3D { DirectionalShadows = true };
        bind.MinimumDistance = 5;
        world.Add(bind).Add(Light.Directional(0, 0, -1));
        var surface = new PixelSurface(20, 10);
        world.Draw(surface);
        Assert.Null(world.Pick(20, 20));
        bind.MinimumDistance = 4;
        world.Draw(surface);
        Assert.Same(bind, world.Pick(20, 20));
    }

    [Fact]
    public void VectorViewBoxAndAtlasPreserveCoordinates()
    {
        var art = VectorArt.Svg(new StringReader("<svg viewBox='4 4 8 8'><circle cx='8' cy='8' r='2' fill='#ff0000'/></svg>"));
        var target = new PixelSurface(8, 4);
        art.Draw(target);
        Assert.Equal(Vector3.UnitX, target.Row(8)[8]);
        var atlas = new TileAtlas(new RgbImage(2, 1, new byte[] { 0, 0, 255, 0, 255, 0 }), 1, 1);
        atlas.Map(target, new int[,] { { 1, -1, 0 } }, 7, 8);
        Assert.Equal(Vector3.UnitY, target.Row(8)[7]);
        Assert.Equal(Vector3.UnitX, target.Row(8)[8]);
        Assert.Equal(Vector3.UnitZ, target.Row(8)[9]);
    }

    [Fact]
    public void HistogramIncludesRightBoundaryAndIgnoresInvalidSamples()
    {
        Assert.Equal(new[] { 2, 2 }, Plots.Histogram([-1, 0, .49, .5, 1, double.NaN, 2], 0, 1, 2));
        var canvas = new Canvas(8, 4);
        Plots.Heatmap(canvas, canvas.Bounds, new double[,] { { 0, .5 }, { .25, 1 } }, default, Rgb.White, "bin");
        Assert.Equal("bin", canvas.HitTest(7, 3, out var index));
        Assert.Equal(3, index);
        Assert.Equal(Rgb.White, canvas[7, 3].Background);
        var snapshot = new CanvasCapture(canvas);
        canvas.Clear(default);
        Assert.NotEmpty(snapshot.Differences(new CanvasCapture(canvas)));
        Assert.Equal(4, snapshot.Hotspots.Count);
    }

    [Fact]
    public void SeriesNavigationSurvivesMissingValuesAndShrinkingData()
    {
        var data = new List<double> { 0, -3, double.NaN, 1, 2, 4 };
        var chart = new SeriesChart().Series("Stream", data, Rgb.White);
        var canvas = new Canvas(54, 11);
        chart.Handle(new KeyInput(ConsoleKey.UpArrow), canvas.Bounds);
        chart.Handle(new KeyInput(ConsoleKey.LeftArrow), canvas.Bounds);
        foreach (var style in Enum.GetValues<SeriesStyle>())
        {
            chart.Style = style;
            chart.Draw(canvas, canvas.Bounds, default);
            Assert.Contains("Stream 2", canvas.ToPlainText());
        }
        data.RemoveRange(1, 5);
        chart.Draw(canvas, canvas.Bounds, default);
        Assert.Equal(-1, chart.Selected);
    }

    [Theory]
    [InlineData(Shading.Phong)]
    [InlineData(Shading.Gouraud)]
    public void SmoothLightingPreservesPickingAndHandlesNonuniformScale(Shading shading)
    {
        var sphere = Mesh.Sphere().SmoothNormals().Material(new Material(Rgb.White) { Shading = shading });
        sphere.Transform = Matrix4x4.CreateScale(.7f, 1, .5f);
        var world = new World3D { FogColor = Vector3.UnitX, FogDensity = .2f };
        var surface = new PixelSurface(40, 20);
        world.Add(sphere).Add(Light.Directional(0, 0, -1)).Draw(surface);
        Assert.Same(sphere, world.Pick(40, 40));
        Assert.All(surface.Pixels, p => Assert.True(float.IsFinite(p.LengthSquared())));
        var center = surface.Row(40)[40];
        Assert.True(center.X > center.Y && center.Y > 0);
    }
}
