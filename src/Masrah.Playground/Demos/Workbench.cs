using Masrah.Workspaces;

namespace Masrah.Playground;

public sealed class Workbench : Scene, IControlInput
{
    private const int Width = 20, Height = 14, Pixels = Width * Height;
    private readonly Rgb?[] paint = new Rgb?[Pixels * 3];
    private readonly ColorPicker picker = new("ink") { Value = Rgb.Cyan };
    private readonly Stack<Rgb?[]> undo = new(), redo = new();
    private int x = 9, y = 6, layer, size;
    private Rect sheet, selection;
    private bool erase, selecting;
    private Rgb?[]? before;
    private (int X, int Y) anchor;
    private string notice = "Drag to paint. Shift+drag to select a rectangle.";
    public bool CapturesPointer => true;
    public int Layer => layer;
    private int Index => layer * Pixels + y * Width + x;
    public Rgb? Sample(int col, int row)
    {
        var i = row * Width + col;
        return paint[2 * Pixels + i] ?? paint[Pixels + i] ?? paint[i];
    }
    public Workbench()
    {
        string[] artwork = ["      ##    ##", "     #gg####gg#", "    #gggggggggg#", "    #g##gggg##g#", "    #g##gggg##g#", "    #ggggyygggg#", "     #yy####yy#", "    #ggyyyyyygg#", "    ##gggggggg##", "      ###  ###"];
        for (var r = 0; r < artwork.Length; r++)
            for (var col = 0; col < artwork[r].Length; col++)
                paint[(r + 2) * Width + col] = artwork[r][col] switch
                {
                    '#' => Rgb.Hex(0x473658),
                    'g' => Rgb.Hex(0x31c2a1),
                    'y' => Rgb.Hex(0xffd868),
                    _ => null
                };
    }
    private void Begin() => before ??= (Rgb?[])paint.Clone();
    private void Commit()
    {
        if (before != null && !paint.AsSpan().SequenceEqual(before))
        {
            if (undo.Count >= 128) undo.Clear();
            undo.Push(before);
            redo.Clear();
        }
        before = null;
    }
    private void Restore(Stack<Rgb?[]> from, Stack<Rgb?[]> to)
    {
        if (!from.TryPop(out var state)) return;
        to.Push((Rgb?[])paint.Clone());
        state.CopyTo(paint, 0);
    }
    private void Dab() => paint[Index] = erase ? null : picker.Value;
    private void Fill()
    {
        var region = selection.IsEmpty ? new Rect(0, 0, Width, Height) : selection;
        Begin();
        for (var j = region.Y; j < region.Bottom; j++) paint.AsSpan(layer * Pixels + j * Width + region.X, region.Width).Fill(erase ? null : picker.Value);
        Commit();
    }
    public bool Handle(InputEvent input, ControlContext context)
    {
        if (input is MouseInput { Button: 0 } m && (m.Kind is MouseKind.Press or MouseKind.Move or MouseKind.Release))
        {
            var col = Math.Clamp((m.X - sheet.X) / (size * 2), 0, Width - 1);
            var row = Math.Clamp((m.Y - sheet.Y) / size, 0, Height - 1);
            if (m.Kind == MouseKind.Press)
            {
                Commit(); Begin();
                anchor = (x, y) = (col, row);
                selecting = m.Modifiers.HasFlag(ConsoleModifiers.Shift);
                if (!selecting) selection = default;
            }
            if (selecting)
            {
                (x, y) = (col, row);
                selection = new(Math.Min(anchor.X, x), Math.Min(anchor.Y, y), Math.Abs(x - anchor.X) + 1, Math.Abs(y - anchor.Y) + 1);
            }
            else if (before != null)
            {
                var steps = Math.Max(1, Math.Max(Math.Abs(x - col), Math.Abs(y - row)));
                var (sx, sy) = (x, y);
                for (var i = 1; i <= steps; i++) { x = sx + (col - sx) * i / steps; y = sy + (row - sy) * i / steps; Dab(); }
            }
            if (m.Kind == MouseKind.Release) Commit();
            return true;
        }
        if (input is not KeyInput k) return false;
        Commit();
        switch (k.Key)
        {
            case ConsoleKey.LeftArrow: x = Math.Max(0, x - 1); break;
            case ConsoleKey.RightArrow: x = Math.Min(Width - 1, x + 1); break;
            case ConsoleKey.UpArrow: y = Math.Max(0, y - 1); break;
            case ConsoleKey.DownArrow: y = Math.Min(Height - 1, y + 1); break;
            case ConsoleKey.Spacebar: Begin(); Dab(); Commit(); break;
            default: return false;
        }
        return true;
    }
    public override void OnKey(KeyInput key)
    {
        switch (key.Key)
        {
            case ConsoleKey.U: Restore(undo, redo); break;
            case ConsoleKey.Y: Restore(redo, undo); break;
            case ConsoleKey.E: erase = !erase; break;
            case ConsoleKey.I: if (Sample(x, y) is { } ink) picker.Value = ink; break;
            case ConsoleKey.G: Fill(); break;
            case ConsoleKey.L: layer = (layer + 1) % 3; break;
            case ConsoleKey.C: selection = default; break;
            case ConsoleKey.S:
                if (!Stage.Live) { notice = "Saving is available in a live session."; break; }
                try
                {
                    using var file = File.Open("sprite.png", FileMode.CreateNew, FileAccess.Write);
                    var pixels = new byte[Pixels * 3];
                    for (var i = 0; i < Pixels; i++)
                    {
                        var rgb = Sample(i % Width, i / Width) ?? Rgb.Black;
                        (pixels[3 * i], pixels[3 * i + 1], pixels[3 * i + 2]) = (rgb.R, rgb.G, rgb.B);
                    }
                    Png.Write(file, new RgbImage(Width, Height, pixels));
                    notice = "Saved sprite.png";
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { notice = e.Message; }
                break;
        }
    }
    public override void Draw(Frame f)
    {
        var c = f.Canvas;
        size = Math.Min((c.Height - 9) / Height, c.Width / (Width * 2));
        if (size < 1) { f.Text(f.Bounds, "WORKBENCH / 40 x 23"); return; }
        sheet = f.Bounds.Row(2, c.Height - 9).Center(Width * size * 2, Height * size);
        var state = f.Control("sheet", sheet, this);
        f.Text(f.Bounds, $" WORKBENCH   /   LAYER {layer + 1}/3    {(erase ? "ERASE" : "PENCIL")}    {picker.Hex}", f.Theme.Primary, CellStyle.Bold);
        for (var j = 0; j < Height; j++)
            for (var i = 0; i < Width; i++)
            {
                var pixel = Sample(i, j);
                var background = pixel ?? ((i + j) % 2 == 0 ? f.Theme.Surface : f.Theme.Panel);
                var area = new Rect(sheet.X + i * 2 * size, sheet.Y + j * size, 2 * size, size);
                c.Fill(area, selection.Contains(i, j) ? background.Brighten(.25) : background);
                if (c.Ascii && pixel != null) f.Text(area, "##", Rgb.White);
                if (i == x && j == y && state.Focused) f.Text(area, "[]", background.Luminance > .5 ? Rgb.Black : Rgb.White);
            }
        f.Widget(picker, f.Bounds.Row(c.Height - 7, 4).Center(48, 4));
        f.Text(f.Bounds.Row(c.Height - 3), " " + notice, f.Theme.Accent);
        f.Text(f.Bounds.Row(c.Height - 2), " Arrows + Space paint   I sample   E erase   L layer   G fill   C deselect");
        f.Text(f.Bounds.Row(c.Height - 1), " Tab color (Enter RGB/HSV, paste hex)   U undo   Y redo   S save PNG", f.Theme.Muted);
    }
}
