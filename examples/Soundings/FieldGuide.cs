using System.Numerics;

namespace Masrah.Examples;

internal sealed partial class Bay
{
    // Use the previous frame's positions for hit-testing, even while the camera moves.
    private readonly record struct Spot(float X, float Y, float W, float H)
    {
        public bool Contains(float x, float y) => W > 0 && MathF.Abs(x - X) <= W && MathF.Abs(y - Y) <= H;
    }
    private Spot Animal, Calf, Plane, DistantPlane, Boat, Mountain, Tower, Breach;

    public int Identify(float x, float y)
    {
        if (y >= waterline) return Animal.Contains(x, y) || Animal.Contains(x - 320, y) ||
            Calf.Contains(x, y) || Calf.Contains(x - 320, y) ? 0 : -1;
        if (Breach.Contains(x, y)) return 0;
        if (Plane.Contains(x, y)) return 1;
        if (DistantPlane.Contains(x, y))
        {
            var pixel = ((int)(y * Height / 180) + farSkip) * Width + (int)(x * Width / 320);
            if ((uint)pixel < foreground.Length && !foreground[pixel]) return 5;
        }
        if (Boat.Contains(x, y)) return 2;
        if (Mountain.Contains(x, y)) return 3;
        if (Tower.Contains(x, y)) return 4;
        return -1;
    }

    // A single set of poses for both terminal images and the browser's path renderer.
    internal static void DrawSubject(Sketch pen, int index)
    {
        switch (index)
        {
            case 0: Orca(new Plate(pen, 154, 100, 1.76f, .05f, -6), false); break;
            case 1: Floatplane(new Plate(pen, 175, 82, 4), .1f); break;
            case 2: Ferry(new Plate(pen, 173, 134, 5), false); break;
            case 3: Rainier(new Plate(pen, -365, -53, 2.4f), false); break;
            case 4: Needle(new Plate(pen, 38, -35, 2), 0x0c223d, 0xffb567); break;
            case 5: Floatplane(new Plate(pen, 145, 82, 4, mirror: true), .1f, distant: true); break;
        }
    }

    // Keep each resulting RGB image's identity stable so moving water never
    // causes another terminal image transmission.
    public static RgbImage Illustration(int index, int scale)
    {
        // Each 32x9 group of surface cells is exactly 64x36 square samples.
        var p = new PixelSurface(32 * scale, 9 * scale);
        for (var y = 0; y < p.Height; y++)
            p.Row(y).Fill(Rgb.Lerp(Rgb.Hex(0xa2ebd9), Rgb.Hex(0x1886a2), y / (double)p.Height).ToVector());
        DrawSubject(new Sketch(p), index);
        return RgbImage.FromSurface(p);
    }
}

internal sealed class FieldGuide
{
    private static readonly (string Title, string First, string Second)[] Entries =
    [
        ("Orca", "Southern residents hunt salmon,", "especially Chinook."),
        ("Floatplane", "The floats are a pair of hulls.", "Lake Union is their runway."),
        ("Washington State Ferry", "With a bow at each end, it can", "depart without turning around."),
        ("Mount Rainier", "On clear days, look southeast", "from Seattle for the volcano."),
        ("Space Needle", "Built for the 1962 World's Fair,", "its silhouette marks Seattle."),
        ("Blue floatplane", "The far flight crosses behind", "the downtown skyline.")
    ];
    private readonly Select entry = Select.Create("subject").Label("SIGHTING").Options(Entries.Select(e => e.Title));
    private readonly RgbImage?[] prints = new RgbImage?[Entries.Length];
    private bool focus, onLeft;
    public bool Open { get; private set; }
    public bool Choosing => Open && entry.IsOpen;
    internal Func<Frame, Rect, int, string, string>? ProjectIllustration { get; set; }

    public void Show(int subject, bool left)
    {
        Open = focus = true;
        onLeft = left;
        entry.SelectedIndex = subject;
    }
    public void Close() => Open = false;

    public void Draw(Frame f, int rows)
    {
        if (!Open) return;
        if (focus) { f.Input.Focus("subject"); focus = false; }
        const int width = 38;
        var box = new Rect(onLeft ? 1 : f.Bounds.Width - width - 1, Math.Max(0, (rows - 20) / 2), width, Math.Min(rows, 20));
        f.Canvas.Register(box, "guide");
        var body = f.Panel(box, " SOUNDINGS  /  FIELD GUIDE ", true);
        f.Widget(entry, body.Row(0, 2));
        var i = entry.SelectedIndex;
        var height = body.Height - 8;
        var mode = f.Canvas.NativeImages ? f.NativeProtocol switch
        {
            ImageProtocol.Kitty => "KITTY", ImageProtocol.ITerm2 => "ITERM2", _ => "SIXEL"
        } : "BLOCKS";
        if (height > 0)
        {
            var area = body.Row(3, height);
            if (ProjectIllustration is { } project) mode = project(f, area, i, Entries[i].Title);
            else
            {
                var scale = f.Canvas.NativeImages && f.CellSize is { } cell
                    ? Math.Clamp(Math.Min((area.Width * cell.Width + 63) / 64, (area.Height * cell.Height + 35) / 36), 5, 32)
                    : 5;
                if (prints[i]?.Width != scale * 64) prints[i] = Bay.Illustration(i, scale);
                f.Image(area, prints[i]!, ImageFit.Contain, cornerRadius: .8f);
            }
        }
        f.Text(body.Row(body.Height - 4), Entries[i].First);
        f.Text(body.Row(body.Height - 3), Entries[i].Second);
        f.Text(body.Row(body.Height - 1), mode + "  /  G close", f.Theme.Accent);
    }
}
