using System.Numerics;
using BenchmarkDotNet.Attributes;
using Masrah;

[MemoryDiagnoser]
public class ShaderBenchmarks
{
    private readonly PixelSurface surface = new(120, 40);
    private readonly Canvas canvas = new(120, 40);
    private float time;

    // A pure procedural field independent of the Playground scenes.
    private static Rgb Ripple(Pixel p)
    {
        var d = Vector2.Distance(p.UV, new Vector2(0.53f, 0.34f));
        var phase = MathF.Sin(d * 6.2f + p.Time) + 0.5f * MathF.Cos(p.UV.X * 4 - p.Time);
        return Themes.Ember.Spectrum(phase * 0.37f);
    }

    [GlobalSetup] public void Setup() => surface.Shader(Ripple);
    [Benchmark] public void Ordered() => surface.Shader(Ripple, time += 0.02f);
    [Benchmark] public void Parallel() => surface.ParallelShader(Ripple, time += 0.02f);
    [Benchmark] public void Present() => surface.Present(canvas, 0, 0, Rgb.Black);
}

[MemoryDiagnoser]
public class ImageBenchmarks
{
    private readonly Canvas canvas = new(120, 40) { NativeImages = true };
    private readonly SixelEncoder cache = new();
    private RgbImage image = null!;

    [Params(32, 1024, 32768)] public int Colors { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var pixels = new byte[320 * 400 * 3];
        var random = new Random(119);
        for (var i = 0; i < pixels.Length; i += 3)
        {
            // Spread a limited or dense set of colors over the 5-bit RGB cube.
            var bin = random.Next(Colors) * 12451 & 32767;
            pixels[i] = (byte)((bin >> 10) * 8);
            pixels[i + 1] = (byte)(((bin >> 5) & 31) * 8);
            pixels[i + 2] = (byte)((bin & 31) * 8);
        }
        image = new RgbImage(320, 400, pixels);
        canvas.Image(new Rect(0, 0, 32, 20), image);
        cache.Encode(image, 320, 400);
    }

    // Fresh writers include packet construction and prevent accidental cache hits.
    [Benchmark] public string Encode() => new SixelEncoder().Encode(image, 320, 400);
    [Benchmark] public string Cached() => cache.Encode(image, 320, 400);
    [Benchmark] public int NativeFrame() => new AnsiWriter().RenderUtf8(canvas).Length;
}
