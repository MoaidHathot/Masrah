namespace Masrah.Playground;

// Shared visual language for the hands-on feature exhibits. All hits use the same
// clipped rectangles as the paint pass; no console or renderer internals required.
internal static class Showroom
{
    public static readonly Rgb Ink = Rgb.Hex(0x081122), Panel = Rgb.Hex(0x101e34), Muted = Rgb.Hex(0x99b2cc),
        Line = Rgb.Hex(0x294561), Mint = Rgb.Hex(0x52f6ce), Gold = Rgb.Hex(0xffcb62), Iris = Rgb.Hex(0xb695ff),
        Ice = Rgb.Hex(0x64ceff), Rose = Rgb.Hex(0xff79ae);

    public static void Head(Frame f, string name, string description, Rgb accent)
    {
        var c = f.Canvas;
        c.Fill(f.Bounds, Ink);
        c.Fill(f.Bounds.Row(0), Panel);
        c.Text(1, 0, $"  {name}  ", Ink, CellStyle.Bold, background: accent);
        c.Text(name.Length + 7, 0, description, Rgb.White, CellStyle.Bold);
        for (var i = Math.Max(0, c.Width - 24); i < c.Width; i++)
            c.Set(i, 0, c.Ascii ? '/' : '╱', Rgb.Lerp(Iris, accent, (i - c.Width + 24) / 24.0));
    }

    public static Rect Card(Frame f, Rect box, string label, Rgb accent)
    {
        if (box.IsEmpty) return box;
        f.Canvas.Box(box, Line, Panel);
        f.Text(box.Row(0).Inset(2, 0), $" {label} ", accent, CellStyle.Bold);
        return box.Inset(2, 1);
    }

    public static bool Chip(Frame f, Rect slot, string id, string text, Rgb accent, bool on = false, bool enabled = true)
    {
        if (slot.IsEmpty) return false;
        var state = f.Control(id, slot, enabled: enabled);
        var hot = state.Hovered || state.Focused;
        var paper = !enabled ? Line : hot ? Rgb.White : on ? accent : Rgb.Lerp(Panel, accent, .17);
        f.Canvas.Fill(slot, paper);
        f.Text(slot.Center(DisplayText.Width(text), 1), text, !enabled ? Muted : hot || on ? Ink : accent, CellStyle.Bold);
        return state.Activated;
    }

    public static void Status(Frame f, string message, string keys)
    {
        var bottom = f.Bounds.Row(f.Bounds.Height - 2, 2);
        f.Canvas.Fill(bottom, Panel);
        f.Text(bottom.Row(0).Inset(1, 0), message, Mint, CellStyle.Bold);
        f.Text(bottom.Row(1).Inset(1, 0), keys, Muted);
    }
}
