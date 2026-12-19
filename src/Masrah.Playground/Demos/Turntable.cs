using System.Numerics;
using Masrah.ThreeD;
using static Masrah.Playground.Showroom;

namespace Masrah.Playground;

/// <summary>A reusable mesh inspector, with a procedurally generated orbital sculpture.</summary>
public sealed class Turntable : Scene
{
    private Viewer3D? viewer;
    private string name = "KINETIC ORRERY";
    private readonly CommandMap actions;
    private readonly CommandPalette palette;
    public Viewer3D Viewer => viewer ??= Sculpture();

    public Turntable()
    {
        actions = new CommandMap(Command.Create("reset", "Fit camera", () => Viewer.Fit()).Shortcut("F4"),
            Command.Create("orbit", "Auto orbit", () => Viewer.AutoRotate = !Viewer.AutoRotate).Shortcut("F5"),
            Command.Create("mode", "Pixel mode", NextMode).Shortcut("F6"),
            Command.Create("projection", "Projection", () => Viewer.Orthographic = !Viewer.Orthographic).Shortcut("F7"),
            Command.Create("wire", "Wireframe", () => Viewer.World.Wireframe = !Viewer.World.Wireframe).Shortcut("F8"),
            Command.Create("palette", "Commands", Search).Shortcut("F3"));
        palette = actions.Palette("commands");
    }
    private void Search() => palette.Open();
    private void NextMode() => Viewer.Mode = (PixelMode)(((int)Viewer.Mode + 1) % Enum.GetValues<PixelMode>().Length);
    internal void Load(string path, string? buffer)
    {
        if (new FileInfo(path).Length > 128 * 1024 * 1024) throw new InvalidDataException("Mesh exceeds 128 MiB.");
        Mesh mesh;
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".stl": mesh = MeshReader.LoadStl(path); break;
            case ".obj": using (var reader = File.OpenText(path)) mesh = MeshReader.Obj(reader); break;
            case ".gltf" when buffer != null:
                if (new FileInfo(buffer).Length > 128 * 1024 * 1024) throw new InvalidDataException("Buffer exceeds 128 MiB.");
                try { mesh = MeshReader.Gltf(File.ReadAllText(path), File.ReadAllBytes(buffer)); }
                catch (Exception error) when (error is IndexOutOfRangeException or InvalidOperationException or KeyNotFoundException)
                { throw new InvalidDataException("Missing or malformed glTF primitive.", error); }
                break;
            default: throw new ArgumentException("Expected .obj, .stl or .gltf with --buffer path.bin.");
        }
        viewer = new Viewer3D("mesh", mesh.Material(Material.Metal(Mint)));
        name = DisplayText.Sanitize(Path.GetFileName(path));
    }
    private static Viewer3D Sculpture()
    {
        var list = new List<Mesh> { Mesh.Sphere(.61f, 24, 16).Material(Material.Metal(Iris)) };
        for (var i = 0; i < 3; i++)
        {
            var radius = .95f + i * .24f;
            var ring = Mesh.Parametric(56, 8, (u, v) =>
            {
                var (s, c) = MathF.SinCos(u * MathF.Tau);
                var (a, b) = MathF.SinCos(v * MathF.Tau);
                return new(c * (radius + .05f * b), s * (radius + .05f * b), a * .05f);
            }).Material(Material.Metal(i == 0 ? Rose : i == 1 ? Mint : Gold));
            ring.Transform = Matrix4x4.CreateRotationX(1.15f) * Matrix4x4.CreateRotationZ(i * 1.12f + .36f);
            list.Add(ring);
            var satellite = Mesh.Sphere(.14f, 12, 8).Material(Material.Metal(Rgb.White));
            satellite.Transform = Matrix4x4.CreateTranslation(radius, 0, 0) * ring.Transform;
            list.Add(satellite);
        }
        var view = new Viewer3D("mesh", list.ToArray());
        view.World.Add(Light.Point(new(1, 2, 2), Ice, 4));
        view.World.Add(Light.Point(new(-2, -1, 1), Rose, 3));
        return view;
    }
    public override void Draw(Frame f)
    {
        Head(f, "TURNTABLE", "MESH LAB    /    " + name, Mint);
        if (f.Bounds.Width < 32 || f.Bounds.Height < 12) { f.Text(f.Bounds.Row(2), "TURNTABLE  /  32 x 12"); return; }
        f.UseCommands(actions);
        var body = f.Bounds.Row(2, f.Bounds.Height - 6).Inset(1, 0);
        var show = body.Width >= 88;
        var view = show ? body with { Width = body.Width - 28 } : body;
        f.Canvas.JoinedBox(view, Line, Ink);
        f.Widget(Viewer, view.Inset(1, 1));
        if (show)
        {
            var pane = new Rect(view.Right - 1, view.Y, 29, view.Height);
            f.Canvas.JoinedBox(pane, Line, Showroom.Panel);
            var info = pane.Inset(2, 1);
            f.Text(info, "SCENE   /   METRICS", Mint, CellStyle.Bold);
            f.Text(info.Row(2), $"Objects      {Viewer.World.Objects.Count}");
            f.Text(info.Row(3), $"Triangles    {Viewer.World.Objects.Sum(x => x.Indices.Length / 3):N0}");
            f.Text(info.Row(4), $"Zoom         {Viewer.Zoom:0.00}x", Ice);
            f.Text(info.Row(5), $"Pitch        {float.RadiansToDegrees(Viewer.Pitch):0} deg", Ice);
            f.Text(info.Row(6), $"Yaw          {float.RadiansToDegrees(Viewer.Yaw):0} deg", Ice);
            f.Text(info.Row(8), "SELECTED", Iris, CellStyle.Bold);
            if (Viewer.Selected is { } selected)
            {
                f.Text(info.Row(9), $"Mesh {Viewer.World.Objects.IndexOf(selected) + 1}  /  {selected.Indices.Length / 3} faces");
                f.Canvas.Fill(info.Row(10), selected.Surface.Color);
            }
            else f.Text(info.Row(9), "Click or press N");
            f.Text(info.Row(12), "M   Cycle material", Muted);
            f.Text(info.Row(13), "L   Change lighting", Muted);
            f.Text(info.Row(14), "N   Next mesh", Muted);
            f.Text(info.Row(16), "F6  Cycle pixel mode", Gold);
            f.Text(info.Row(17), "Try Sextants or Braille", Muted);
        }
        f.ShortcutBar(f.Bounds.Row(f.Bounds.Height - 3).Inset(2, 0), actions);
        Status(f, $"{Viewer.Mode}    /    {(Viewer.Orthographic ? "Orthographic" : "Perspective")}    /    {(Viewer.World.Wireframe ? "Wireframe" : "Shaded")}    /    {(Viewer.AutoRotate ? "Auto" : "Manual")}",
            " Arrows / drag orbit   Shift pan   Wheel +/- zoom   W wire   P projection   L light   M color   N pick   R fit");
        f.Center(palette);
    }
}
