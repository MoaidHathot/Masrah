using Masrah.Workspaces;
using System.Globalization;
using System.Numerics;
using static Masrah.Playground.Showroom;
using static System.MathF;

namespace Masrah.Playground;

/// <summary>A festival pass built from bound, live controls. No ticket service or external assets.</summary>
public sealed class Atelier : Scene
{
    private readonly TextInput guest = TextInput.Create("guest").Label("GUEST NAME").Required();
    private readonly ComboBox city = new("city", ["Acre", "Amman", "Bergen", "Granada", "Kyoto", "Oslo", "Seattle", "Seoul", "Tokyo"]);
    private readonly NumberInput<int> seats = new NumberInput<int>("seats", 1, 12, 1, 2).Label("Guests");
    private readonly RadioGroup access = RadioGroup.Create("access").Label("Access level").Options("Dusk", "Moon", "All night");
    private readonly DatePicker date = new("date", new(2027, 7, 17));
    private readonly RangeSlider hours = new("hours", .15, .8);
    private readonly ColorPicker tint = new("ink") { Value = Rgb.Hex(0xff9556) };
    private readonly Toggle reflection = new Toggle("reflection") { Value = true }.Label("Water reflections");
    private readonly Checkbox stars = new Checkbox("stars") { Value = true }.Label("Meteor shower");
    private readonly TagInput tags = new("tags") { Value = ["Live", "Outdoor"] };
    private readonly Breadcrumbs crumbs = new("trail", "Guest", "Schedule", "Artwork");
    private readonly Stepper steps;
    private readonly CommandMap commands;
    private readonly Dialog issue = new("issue", "ISSUE FESTIVAL PASS", "");
    private readonly Confetti confetti = new();
    private bool preview, celebrate;
    private string message = "Edit a field to change the ticket. F4 advances to the next set of controls.";
    public int Page => steps.Page;
    public int Issued { get; private set; }
    public Atelier()
    {
        guest.Value = "Mira Haddad";
        city.Label("City").Value = "Acre";
        access.SelectedIndex = 1;
        steps = new("pages", new View(38, 17, Guest), new View(38, 17, Schedule), new View(38, 17, Artwork));
        steps.CanMove = (_, target) => target == 0 || Valid();
        crumbs.Select(0);
        steps.Changed += i => { crumbs.Select(i); preview = false; message = "Tab to move between controls. F3 issues the finished pass."; };
        crumbs.Chosen += i => steps.Go(i);
        commands = new(Command.Create("step", "Next", () => steps.Go((Page + 1) % 3)).Shortcut("F4"),
            Command.Create("preview", "Preview", () => preview = !preview).Shortcut("F5"),
            Command.Create("issue", "Issue", Review).Shortcut("F3"));
        issue.Closed += yes =>
        {
            if (!yes) return;
            Issued++; celebrate = true; preview = true;
            message = $"Pass {Issued:D3} issued to {guest.Value}. F5 returns to editing.";
        };
    }
    private bool Valid()
    {
        if (!string.IsNullOrWhiteSpace(guest.Value)) return true;
        message = "Add a guest name before continuing.";
        Stage.Input.Focus("guest");
        return false;
    }
    private void Review()
    {
        if (!Valid()) return;
        issue.Message = $"{guest.Value}  /  {seats.Value} guests in {city.Value} on {Date()}. Issue this demo pass?";
        issue.Open();
    }
    private string Date() => date.Value.ToString("dd MMM yyyy", CultureInfo.InvariantCulture).ToUpperInvariant();
    private void Guest(Frame f, Rect box)
    {
        f.Widget(guest, box.Row(0, 4));
        f.Widget(city, box.Row(4, city.Editing ? 6 : 1));
        if (city.Editing) return;
        f.Widget(seats, box.Row(6));
        f.Widget(access, box.Row(10, 2));
        f.Text(box.Row(14), "Type in City for autocomplete.", Muted);
        f.Text(box.Row(15), "Enter confirms the highlighted option.", Muted);
    }
    private void Schedule(Frame f, Rect box)
    {
        f.Widget(date, box.Row(0, 8).Center(21, 8));
        f.Text(box.Row(9), $"ARRIVAL   {Window()}", Mint, CellStyle.Bold);
        f.Widget(hours, box.Row(11));
        f.Text(box.Row(13), "PgUp / PgDn change month.", Muted);
        f.Text(box.Row(14), "Space switches range handles.", Muted);
    }
    private string Window() => $"{16 + (int)(hours.Value.Low * 7):00}:00 - {16 + (int)(hours.Value.High * 7):00}:00";
    private void Artwork(Frame f, Rect box)
    {
        f.Widget(tint, box.Row(0, 4));
        f.Widget(reflection, box.Row(5));
        f.Widget(stars, box.Row(7));
        f.Text(box.Row(9), "TAGS • comma or Enter to add", Ice);
        f.Widget(tags, box.Row(10));
        f.Text(box.Row(13), "Enter switches RGB / HSV.", Muted);
        f.Text(box.Row(14), "Paste hex or drag a color channel.", Muted);
    }
    private void Poster(Frame f, Rect area)
    {
        if (area.IsEmpty) return;
        var art = f.Artwork(area);
        var p = art.Surface;
        var brush = new Sketch(p);
        var accent = tint.Value.ToVector();
        var h = p.Height; var w = p.Width;
        var t = (float)(f.Seconds % 120);
        var shore = (int)(h * .76f);
        var sun = new Vector2(w * .65f, h * .43f);
        for (var y = 0; y < h; y++)
        {
            var v = y / (float)h;
            var color = Vector3.Lerp(new(.13f, .07f, .32f), accent, v * v * 1.5f);
            p.Row(y).Fill(color);
        }
        if (stars.Value) for (var i = 0; i < 140; i++)
        {
            var x = (int)((i * 2377 % (area.Width * 2)) * art.PixelScale.X);
            var y = (int)((i * 2591 % Math.Max(1, (int)(area.Height * 4 * .76f))) * art.PixelScale.Y);
            var sparkle = Vector3.One * (.42f + .35f * Sin(t * 3 + i));
            p.Add(x, y, sparkle);
            if (art.Scale > 1) p.Glow(x, y, sparkle, art.Scale * .45f, .7f);
            if (i < 3)
            {
                var pos = new Vector2((w * .4f + i * .34f * w - t * 13 * art.PixelScale.X % w + w) % w, y * .6f);
                brush.Line(pos, pos + new Vector2(8, -3) * art.PixelScale, Rgb.White, .8f * art.Scale, .7f);
            }
        }
        p.Glow(sun.X, sun.Y, accent, h * .4f, .85f);
        brush.Circle(sun.X, sun.Y, h * .235f, new(1, .92f, .66f));
        brush.Ring(sun.X, sun.Y, h * .29f, .75f, new(1, .84f, .65f));
        for (var range = 0; range < 4; range++)
        {
            var color = Vector3.Lerp(accent, new(.03f, .055f, .16f), .48f + range * .165f);
            for (var x = 0; x < w; x++)
            {
                var v = x / (float)w;
                var y0 = (int)(h * (.48f + range * .087f + .095f * Sin(10 * v + range * 3) + .04f * Sin(32 * v + range) + .012f * Cos(x)));
                for (var y = Math.Max(y0, 0); y < h; y++) p.Pixels[y * w + x] = color;
            }
        }
        for (var i = 0; i < 13; i++)
        {
            var x = (int)((i * 35 % (area.Width * 2)) * art.PixelScale.X);
            var dome = (i % 4 + 2) * h * .024f;
            brush.RoundRect(x - dome, shore - dome * 1.6f, x + dome, shore + 4, dome * .22f, Ink.ToVector());
            brush.Circle(x, shore - dome * 1.5f, dome * .85f, Ink.ToVector());
            brush.Line(new(x, shore - dome * 2), new(x, shore - dome * 3), Ink);
            p.Glow(x, shore - dome, Gold.ToVector(), 1.2f * art.Scale, .96f);
        }
        if (reflection.Value) p.Reflect(shore, t, .9f, 3);
        art.Present();
    }
    private void Pass(Frame f, Rect box)
    {
        var c = f.Canvas;
        c.Box(box, tint.Value, Rgb.Hex(0xffebce), BoxStyle.Double);
        var body = box.Inset(1, 1);
        var art = body.Row(0, body.Height - 9);
        Poster(f, art);
        c.Text(art.X + 1, art.Y, "  NIGHTFALL  /  OPEN AIR  ", Rgb.White, CellStyle.Bold, art.Width - 2, Ink);
        var stub = body.Below(art.Height).Inset(2, 0);
        f.Text(stub.Row(0), $"{city.Value.ToUpperInvariant()}    /    {Date()}    /    {access.Value}", Ink, CellStyle.Bold);
        f.Text(stub.Row(1), $"{guest.Value}    x{seats.Value}    {Window()}", Ink);
        f.Text(stub.Row(2), string.Join("    ", tags.Value), Rgb.Hex(0x685270));
        c.HorizontalLine(stub.X, stub.Y + 3, stub.Width, Rgb.Hex(0xb08a7d), '-');
        for (var x = 0; x < stub.Width * 2 / 3; x++)
            if (((x * 97 + date.Value.DayNumber) % 17) < 9) c.Fill(stub.X + x, stub.Y + 4, 1, 3, Ink, c.Ascii ? '|' : ' ', Ink);
        f.Text(stub.Row(5).SplitLeft(stub.Width * 2 / 3 + 2).Right, $"NF-{Issued + 1:D4}", Ink, CellStyle.Bold);
        f.Text(stub.Row(7), "SAMPLE PASS   /   NOT VALID FOR ADMISSION", Ink);
    }
    public override void Draw(Frame f)
    {
        Head(f, "ATELIER", "NIGHTFALL   /   FESTIVAL PASS DESIGNER", Gold);
        if (f.Bounds.Width < 36 || f.Bounds.Height < 19) { f.Text(f.Bounds.Row(2), "ATELIER / resize to 36 x 19"); return; }
        f.UseCommands(commands);
        var body = f.Bounds.Row(3, f.Bounds.Height - 7).Inset(2, 0);
        var wide = body.Width >= 78;
        var (left, right) = body.SplitLeft(preview ? 0 : wide ? Math.Min(body.Width / 2, 44) : body.Width, 2);
        if (!left.IsEmpty)
        {
            var edit = Card(f, left, $"STEP {Page + 1} / 3", Iris);
            f.Widget(crumbs, edit.Row(0));
            f.Widget(steps, edit.Below(2));
        }
        if (!right.IsEmpty) Pass(f, right);
        f.ShortcutBar(f.Bounds.Row(f.Bounds.Height - 3).Inset(2, 0), commands);
        Status(f, message, " F4 next   F5 full pass / edit   F3 issue   Tab controls   Arrows change   Enter accept");
        f.Center(issue);
        if (celebrate) { confetti.Burst(f.Seconds, f.Bounds.Width, f.Bounds.Height, 130); celebrate = false; }
        if (confetti.Active(f.Seconds)) confetti.Draw(f.Canvas, f.Theme, f.Seconds);
        if (!f.Paused && (!right.IsEmpty || confetti.Active(f.Seconds))) f.RequestNextFrame("Poster");
    }
}
