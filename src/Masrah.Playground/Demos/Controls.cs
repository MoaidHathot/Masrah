namespace Masrah.Playground;

public sealed class Controls : Scene
{
    private readonly TextField name = new(80);
    private readonly Confetti confetti = new();
    private string? ticket;

    public override void Draw(Frame f)
    {
        var body = f.Panel(f.Bounds.Center(70, 19), " BOX OFFICE / F1 gallery ", true);
        f.Text(body.Row(1), "A window seat on Midnight Express", f.Theme.Secondary, CellStyle.Bold);
        f.Text(body.Row(2), "Seattle    →    Portland      /      Departure 23:45", f.Theme.Muted);
        var enter = f.Field("passenger", body.Row(4, 4), name, "PASSENGER NAME", "Type or paste a name");
        var (request, theme) = body.Row(10, 3).SplitLeft(body.Width * 2 / 3, 2);
        if (f.Button("reserve", request, "PRINT TICKET") || enter)
        {
            ticket = $"Boarding pass: {(name.IsEmpty ? "Guest" : name.Text)}   /   Car 02   Seat 7A";
            if (!f.Paused) confetti.Burst(f.Seconds, f.Bounds.Width, f.Bounds.Height, 80);
        }
        if (f.Button("theme", theme, "PALETTE")) f.NextTheme();
        f.Text(body.Row(15), ticket ?? "Tab focus    Enter select    Esc leave", f.Theme.Primary);
        confetti.Draw(f.Canvas, f.Theme, f.Seconds);
    }
}
