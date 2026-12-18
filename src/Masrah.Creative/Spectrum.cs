using System.Numerics;

namespace Masrah.Creative;

/// <summary>Windowed, single-sided FFT of mono PCM. Owns all scratch. Magnitudes are linear, not dB.</summary>
public sealed class Spectrum
{
    private readonly Complex[] bins, roots;
    private readonly float[] magnitudes, window;
    private readonly int[] reverse;
    private readonly double gain;
    private double envelope;
    public int Size => bins.Length;
    public double Rms { get; private set; }
    public bool Beat { get; private set; }
    public ReadOnlySpan<float> Magnitudes => magnitudes;
    public Spectrum(int size = 1024)
    {
        if (size is < 8 or > 1048576 || !BitOperations.IsPow2(size)) throw new ArgumentOutOfRangeException(nameof(size));
        bins = new Complex[size];
        roots = new Complex[size / 2];
        reverse = new int[size];
        magnitudes = new float[size / 2 + 1];
        window = new float[size];
        for (var i = 0; i < size; i++)
        {
            var theta = Math.Tau * i / size;
            window[i] = (float)(.42 - .5 * Math.Cos(theta) + .08 * Math.Cos(2 * theta));
            gain += window[i];
            reverse[i] = reverse[i / 2] / 2 + (i % 2) * (size / 2);
            if (i < roots.Length) roots[i] = Complex.FromPolarCoordinates(1, -theta);
        }
    }
    public void Analyze(ReadOnlySpan<float> mono, float smoothing = .65f)
    {
        if (mono.Length != Size) throw new ArgumentException("Pass one window of samples.", nameof(mono));
        if (!(smoothing >= 0 && smoothing < 1)) throw new ArgumentOutOfRangeException(nameof(smoothing));
        double energy = 0;
        for (var i = 0; i < mono.Length; i++)
        {
            var v = float.IsFinite(mono[i]) ? mono[i] : 0;
            bins[reverse[i]] = new Complex(v * window[i], 0);
            energy += (double)v * v;
        }
        Rms = Math.Sqrt(energy / Size);
        Beat = Rms > Math.Max(.025, envelope * 1.55);
        envelope = Math.Max(Rms, envelope * .9);
        for (var width = 2; width <= Size; width *= 2)
            for (var start = 0; start < Size; start += width)
                for (var i = 0; i < width / 2; i++)
                {
                    var a = bins[start + i];
                    var b = bins[start + i + width / 2] * roots[i * (Size / width)];
                    bins[start + i] = a + b;
                    bins[start + i + width / 2] = a - b;
                }
        for (var i = 0; i < magnitudes.Length; i++)
        {
            var scale = i == 0 || i == Size / 2 ? 1 : 2;
            var magnitude = (float)(scale * bins[i].Magnitude / gain);
            magnitudes[i] = float.Lerp(magnitude, magnitudes[i], smoothing);
        }
    }
    public static void Waveform(PixelSurface surface, ReadOnlySpan<float> mono, Rgb ink, float amplitude = .42f)
    {
        if (mono.IsEmpty) return;
        var pen = new Sketch(surface);
        var last = new Vector2(0, surface.Height / 2f);
        for (var x = 0; x < surface.Width; x++)
        {
            var sample = mono[(int)((long)x * mono.Length / surface.Width)];
            var p = new Vector2(x, (.5f - Math.Clamp(sample, -1, 1) * amplitude) * surface.Height);
            pen.Line(last, p, ink, 1.5f);
            last = p;
        }
    }
}
