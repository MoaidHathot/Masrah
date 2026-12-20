namespace Masrah.Examples;

internal sealed partial class Postcards
{
    partial void Project(Frame f, Rect area, int index, string title, ref bool rendered);
    private static readonly (string Title, string A, string B, string C)[] Places =
    [
        ("Old Port", "Acre, also called Akko or Akka,", "is a walled Mediterranean port.", "Fishing boats still use the harbor."),
        ("Akko Light", "Look for the black and white checks", "on the lighthouse at the southwest", "corner of the old city walls."),
        ("Al-Jazzar Mosque", "The green dome and tall minaret", "of this 18th-century mosque rise", "above the Old City roofs."),
        ("Khan al-Umdan", "The Inn of the Columns has forty", "granite columns. Merchants stored", "goods below and lodged upstairs."),
        ("Templars' Tunnel", "The passage ran beneath the city", "to the port. Its lower walls are", "cut from the natural rock.")
    ];
    private readonly Select place = Select.Create("acre-place").Label("OLD CITY / ISRAEL").Options(Places.Select(p => p.Title));
    private readonly RgbImage?[] stamps = new RgbImage?[Places.Length];
    private bool focus, left;
    public bool Visible { get; private set; }
    public bool Choosing => Visible && place.IsOpen;

    public void Open(AcreStop stop, float x = .4f, float y = .75f)
    {
        // Hit regions in the same 320 x 180 coordinates as the artwork. A click
        // on a boat below the mosque belongs to the port, not the skyline.
        var u = x * 320;
        var v = y * 180;
        place.SelectedIndex = stop switch
        {
            AcreStop.Khan => 3,
            AcreStop.Tunnel => 4,
            _ when u is >= 22 and <= 50 && v is >= 35 and <= 90 => 1,
            _ when u is >= 176 and <= 260 && v is >= 8 and <= 81 => 2,
            _ when u is >= 130 and <= 152 && v is >= 36 and <= 92 => 3,
            _ => 0
        };
        left = x > .5f;
        Visible = focus = true;
    }

    public void Close() => Visible = false;

    public void Draw(Frame f, int rows)
    {
        if (!Visible) return;
        if (focus) { f.Input.Focus(place.Id); focus = false; }
        var w = Math.Min(42, f.Bounds.Width - 2);
        var box = new Rect(left ? 1 : f.Bounds.Right - w - 1, Math.Max(0, (rows - 23) / 2), w, Math.Min(rows, 23));
        f.Canvas.Register(box, "postcard");
        var panel = f.Panel(box, " POSTCARDS FROM ACRE ", true);
        f.Widget(place, panel.Row(0, 2));
        var index = place.SelectedIndex;
        var h = panel.Height - 9;
        if (h > 0)
        {
            var area = panel.Row(3, h);
            bool projected = false;
            Project(f, area, index, Places[index].Title, ref projected);
            if (!projected) f.Image(area, stamps[index] ??= AcreArt.Stamp(index));
        }
        var card = Places[index];
        f.Text(panel.Row(panel.Height - 5), card.A);
        f.Text(panel.Row(panel.Height - 4), card.B);
        f.Text(panel.Row(panel.Height - 3), card.C);
        f.Text(panel.Row(panel.Height - 1), "Arrows browse   G close", f.Theme.Warning);
    }
}

internal sealed partial class AcreArt
{
    // Printed once at 320 x 180, regardless of the terminal viewport. Stable
    // image identities keep the packet out of subsequent animation frames.
    public static RgbImage Stamp(int index)
    {
        var surface = new PixelSurface(160, 45);
        DrawStamp(new Sketch(surface), index);
        var bytes = new byte[3 * surface.Pixels.Length];
        for (var i = 0; i < surface.Pixels.Length; i++)
        {
            var c = Rgb.FromVector(surface.Pixels[i]);
            (bytes[i * 3], bytes[i * 3 + 1], bytes[i * 3 + 2]) = (c.R, c.G, c.B);
        }
        return new(surface.Width, surface.Height, bytes);
    }

    private static void DrawStamp(Sketch pen, int index)
    {
        Sky(pen, index is 3 or 4, true);
        var a = new Plate(pen);
        a.Bar(0x0c5169, 0, 142, 320, 38);
        for (var i = 0; i < 38; i++) a.Bar(0x2491a5, i * 37 % 320, 145 + i * 19 % 31, 7 + i % 12);
        switch (index)
        {
            case 0: Sailboat(new Plate(pen, 168, 145, 2.35f), true); break;
            case 1: Lighthouse(new Plate(pen, 174, 142, 2.32f), false); break;
            case 2: Mosque(new Plate(pen, 190, 136, 2), false); break;
            case 3:
                ClockTower(new Plate(pen, 160, 153, 2.1f), false);
                ClockHands(new Plate(pen, 160, 153, 2.1f), 1);
                break;
            case 4: Hanging(pen, 160, 89, 4, 0, true); break;
        }
        Birds(a, 0, 31, 3);
        const int paper = 0xffedc2;
        for (var i = 0; i < 320; i += 10) { a.Bar(paper, i, 0, 7, 7); a.Bar(paper, i, 173, 7, 7); }
        for (var i = 0; i < 180; i += 10) { a.Bar(paper, 0, i, 7, 7); a.Bar(paper, 313, i, 7, 7); }
        a.Bar(paper, 5, 5, 310, 6); a.Bar(paper, 5, 169, 310, 6);
        a.Bar(paper, 5, 5, 6, 170); a.Bar(paper, 309, 5, 6, 170);
    }
}
