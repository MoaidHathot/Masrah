using Masrah.Creative;

namespace Masrah.Playground;

/// <summary>Reproducible offline PCM synthesizer. This exhibit never opens an audio device.</summary>
public sealed class Afterglow : Scene
{
    private static readonly string[] Patches = ["Sine", "Square", "Triangle"];
    private readonly Spectrum analyzer = new(512);
    private readonly float[] audio = new float[512];
    private readonly Emitter pulses = Emitter.Preset(ParticleStyle.Fireworks, 600);
    private readonly EffectStack effects = new EffectStack().Bloom(2, .55f, .8f).Vignette(.42f);
    private int patch, tempo = 110;
    private double position;
    private bool hold;
    public int Tempo => tempo;
    public override void OnKey(KeyInput key)
    {
        switch (key.Key)
        {
            case >= ConsoleKey.D1 and <= ConsoleKey.D3: patch = key.Key - ConsoleKey.D1; break;
            case ConsoleKey.UpArrow: tempo = Math.Min(190, tempo + 5); break;
            case ConsoleKey.DownArrow: tempo = Math.Max(40, tempo - 5); break;
            case ConsoleKey.LeftArrow: position = Math.Max(0, position - 1); break;
            case ConsoleKey.RightArrow: position += 1; break;
            case ConsoleKey.P: hold = !hold; break;
        }
    }
    public override void Draw(Frame f)
    {
        var area = f.Bounds.Row(2, f.Bounds.Height - 5);
        if (area.IsEmpty) { f.Text(f.Bounds, "AFTERGLOW"); return; }
        var surface = f.Surface(area.Width, area.Height, Rgb.Hex(0x0a031a));
        var dt = hold ? TimeSpan.Zero : f.Delta;
        position += dt.TotalSeconds;
        var playhead = f.Draggable("playhead", f.Bounds.Row(area.Bottom));
        if (playhead.Dragging || playhead.Released) position = Math.Clamp(16d * playhead.X / f.Bounds.Width, 0, 15.99);
        var beat = position * tempo / 60;
        var note = (int)beat % 8;
        ReadOnlySpan<int> tones = [7, 12, 18, 10, 22, 15, 9, 14];
        for (var i = 0; i < audio.Length; i++)
        {
            var p = (float)(Math.Tau * (position * 16 + (double)i / audio.Length));
            var a = p * tones[note];
            var wave = patch switch { 0 => MathF.Sin(a), 1 => MathF.Sign(MathF.Sin(a)), _ => 2 * MathF.Asin(MathF.Sin(a)) / MathF.PI };
            audio[i] = (wave * .6f + MathF.Sin(a * 2) * .28f + MathF.Sin(p * 4) * .12f) * (.23f + .77f * MathF.Exp(-3 * (float)(beat % 1)));
        }
        if (!hold || dt > TimeSpan.Zero || analyzer.Rms == 0) analyzer.Analyze(audio, dt == TimeSpan.Zero ? 0 : .28f);
        var bins = analyzer.Magnitudes;
        var mid = surface.Height * .5f;
        for (var x = 0; x < surface.Width; x++)
        {
            var u = (double)x / surface.Width;
            var bin = x * Math.Min(80, bins.Length) / surface.Width;
            var height = Math.Min(mid, mid * 1.4f * MathF.Sqrt(bins[bin]));
            var rgb = Themes.Synthwave.Spectrum(u + position * .06).ToVector();
            for (var y = 0; y < height; y++)
            {
                surface.Add(x, (int)mid - y, rgb * (.65f + y / mid * .45f));
                surface.Add(x, (int)mid + y, rgb * .34f);
            }
        }
        Spectrum.Waveform(surface, audio, Rgb.White, .25f);
        pulses.Origin = new(surface.Width / 2, mid);
        if (analyzer.Beat && dt > TimeSpan.Zero) pulses.Burst(70);
        pulses.Update(dt);
        pulses.Draw(surface);
        effects.Apply(surface);
        surface.Present(f.Canvas, area.X, area.Y, f.Theme.Background);
        f.Text(f.Bounds, $" AFTERGLOW   /   PCM LAB    {tempo} BPM    {Patches[patch]}", f.Theme.Accent, CellStyle.Bold);
        f.Text(f.Bounds.Row(1), $" 512 samples    RMS {analyzer.Rms:F3}    {(hold ? "HOLD" : "LIVE")}", f.Theme.Primary);
        f.Canvas.HorizontalLine(0, area.Bottom, area.Width, f.Theme.Muted);
        f.Canvas.Set((int)(position % 16 * area.Width / 16), area.Bottom, '|', f.Theme.Accent);
        f.Text(f.Bounds.Row(area.Bottom + 1), " 1/2/3 oscillator   Up/down tempo   Left/right seek   Drag timeline   P hold");
        f.Text(f.Bounds.Row(area.Bottom + 2), " Synthesized PCM / visual only", f.Theme.Muted);
        if (!hold && !f.Paused) f.RequestNextFrame("Spectrum");
    }
}
