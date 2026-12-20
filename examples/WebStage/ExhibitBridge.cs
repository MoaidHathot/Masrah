using System.Numerics;

namespace Masrah.Examples;

// Preserve the terminal scene's time, layout and hit targets. Only the art layer is
// projected. Neither the board simulation nor the illustrated geometry lives in JS.
internal sealed class Projection
{
    public bool Enabled { get; set; }
    public DrawList? Picture { get; private set; }
    private readonly DrawList batch = new();

    public bool Begin(Frame frame, Rect slot, out DrawList list)
    {
        Picture = null;
        list = batch;
        if (!Enabled || frame.Diagnostics.Inspecting || frame.Diagnostics.XRay || frame.Diagnostics.ShowStats) return false;
        for (int y = slot.Y; y < slot.Bottom; y++) frame.Canvas.Row(y).Slice(slot.X, slot.Width).Clear();
        batch.Clear();
        Picture = batch;
        return true;
    }
}

public sealed partial class Acre
{
    internal Projection Projection { get; } = new();
    internal (int Index, string Title, Rect Slot)? Stamp => cards.Print;
    private readonly Sketch sheet = new(new PixelSurface(160, 45));

    internal byte[] Illustration(int id) => AcreArt.Illustration(sheet, id);

    partial void Project(Frame f, AcreStop from, AcreStop to, float progress, float time, Vector2 pointer, ref bool rendered)
    {
        cards.Print = null;
        cards.Projecting = rendered = Projection.Begin(f, f.Bounds.Row(0, f.Bounds.Height - 2), out var list);
        if (!rendered) return;
        if (progress >= 1) from = to;
        if (progress <= 0) to = from;
        float phase = time * MathF.Tau / 20;
        list.Write((int)from, (int)to, progress, phase, twilight, lamps ? 1 : 0, pointer.X, pointer.Y);
        try
        {
            Plate.Target = list;
            AcreArt.Actors(sheet, from, phase, twilight, lamps);
            if (from != to)
            {
                list.Write(-1);
                AcreArt.Actors(sheet, to, phase, twilight, lamps);
            }
        }
        finally { Plate.Target = null; }
    }
}

internal sealed partial class Postcards
{
    internal bool Projecting;
    internal (int Index, string Title, Rect Slot)? Print;
    partial void Project(Frame f, Rect area, int index, string title, ref bool rendered)
    {
        if (!Projecting) return;
        for (int y = area.Y; y < area.Bottom; y++) f.Canvas.Row(y).Slice(area.X, area.Width).Clear();
        Print = (index, title, area);
        rendered = true;
    }
}

internal sealed partial class AcreArt
{
    internal static byte[] Illustration(Sketch pen, int id)
    {
        var list = new DrawList();
        try
        {
            Plate.Target = list;
            if (id >= 4) DrawStamp(pen, id - 4);
            else
            {
                bool dark = (id & 1) != 0;
                Sky(pen, dark, id < 2);
                if (id < 2) Waterfront(pen, dark);
                else Courtyard(pen, dark);
            }
        }
        finally { Plate.Target = null; }
        return list.Packet();
    }

    internal static void Actors(Sketch pen, AcreStop stop, float phase, float twilight, bool lamps)
    {
        if (stop == AcreStop.Tunnel) Vault.Details(pen, phase, phase / MathF.Tau * 13.5f, 1 - .52f * twilight, lamps);
        else if (stop == AcreStop.Khan) Khan(pen, phase, twilight, lamps);
        else Port(pen, phase, twilight, lamps);
    }
}

public sealed partial class PrismRelay
{
    internal Projection Projection { get; } = new();
    partial void Project(Frame f, Layout layout, float time, float since, ref bool rendered)
    {
        var grid = layout.Grid;
        rendered = Projection.Begin(f, grid, out var list);
        if (!rendered) return;
        int hover = grid.Contains(f.Input.MouseX, f.Input.MouseY)
            ? (f.Input.MouseY - grid.Y) / layout.TileHeight * RelayBoard.Columns + (f.Input.MouseX - grid.X) / layout.TileWidth : -1;
        list.Write(grid.X, grid.Y, grid.Width, grid.Height, RelayBoard.Columns, RelayBoard.Rows,
            time, lastTurn, since, selected, hover, Board.Solved ? 1 : 0, rules ? 1 : 0, hint ? 1 : 0);
        for (int i = 0; i < RelayBoard.Columns * RelayBoard.Rows; i++)
        {
            list.Write(Board.Tile(i), Board.Target(i), Board.Received(i));
            for (int d = 0; d < 4; d++) list.Write(Board.Arm(i, d), Board.Beam(i, d), Board.Distance(i, d));
        }
    }
}
