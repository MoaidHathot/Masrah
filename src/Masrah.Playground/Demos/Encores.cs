namespace Masrah.Playground;

public sealed class Encores : Scene
{
    private Canvas? first, second;
    private int offset;
    private readonly Keyframes act = new(new(0, 0), new(1.32, 0), new(3.72, 1), new(4, 1));
    public override void OnKey(KeyInput key)
    {
        if (key.Key == ConsoleKey.Enter) offset++;
    }
    public override void Draw(Frame f)
    {
        var c = f.Canvas;
        if (first is null || second is null || first.Width != c.Width || first.Height != c.Height)
        {
            first = new(c.Width, c.Height) { Ascii = c.Ascii };
            second = new(c.Width, c.Height) { Ascii = c.Ascii };
        }
        var scene = (int)(f.Seconds / 4) + offset;
        var from = scene % 2 == 0 ? first : second;
        var to = scene % 2 == 0 ? second : first;
        Widgets.Backdrop(first, Themes.Synthwave, f.Seconds, f.Snapshot);
        Widgets.Backdrop(second, Themes.Ember, f.Seconds, f.Snapshot);
        PixelFont.Draw(first, (c.Width - PixelFont.Measure("ACT ONE")) / 2, c.Height / 2 - 2, "ACT ONE", Themes.Synthwave, f.Seconds);
        PixelFont.Draw(second, (c.Width - PixelFont.Measure("ACT TWO")) / 2, c.Height / 2 - 2, "ACT TWO", Themes.Ember, f.Seconds);
        var progress = act.At(f.Seconds, loop: true);
        if (progress is 0 or 1) c.Blit(progress == 0 ? from : to);
        else if (scene % 2 == 0) Transitions.Curtains(c, from, to, progress, f.Theme, f.Seconds, "MASRAH", "INTERMISSION");
        else Transitions.Wipe(c, from, to, progress, f.Theme);
        c.Text(2, c.Height - 2, " ENCORES   /   CURTAINS + WIPE    Enter: skip ", f.Theme.Primary, background: f.Theme.Background);
        f.RequestNextFrame();
    }
}
