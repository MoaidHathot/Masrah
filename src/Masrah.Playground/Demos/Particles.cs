namespace Masrah.Playground;

public sealed class Particles : Scene
{
    private readonly Confetti confetti = new(73);
    public override void Draw(Frame f)
    {
        var c = f.Canvas;
        var t = f.Seconds;
        var art = f.Artwork(c.Bounds);
        var p = art.Surface;
        float scale = art.Scale;
        for (var i = 0; i < 145; i++)
        {
            var phase = i * 2.39996 + t * (0.1 + (i % 9) * 0.022);
            var x = (float)(p.Width * 0.5 + Math.Sin(phase) * (i % 23) / 47 * p.Width);
            var y = (float)(p.Height * 0.50 + Math.Cos(phase * 2 + t * 0.5) * p.Height * (i % 17 + 1) / 36);
            var color = f.Theme.Spectrum(i * 0.11 + t * 0.04).ToVector();
            var energy = 0.3f + 0.28f * MathF.Sin((float)t * 2 + i);
            p.Glow(x, y, color, (3 + i % 4) * scale, energy * 0.27f);
            p.Glow(x, y, color, 1.4f * scale, energy * 2.5f);
        }
        p.Bloom((int)(4 * scale), 0.36f, 2.5f);
        art.Present();
        var area = c.Bounds.Center(49, 3);
        c.Box(area, f.Theme.Primary, f.Theme.Panel);
        f.Text(area.Row(1).Inset(2, 0), "FIREFLY GARDEN  /  Enter or click for sparks", f.Theme.Text);
        if (f.Input.Pressed(ConsoleKey.Enter) || f.Input.Events.Any(e => e is MouseInput { Kind: MouseKind.Press }))
            confetti.Burst(t, c.Width, c.Height, 180);
        confetti.Draw(c, f.Theme, t);
        f.RequestNextFrame();
    }
}
