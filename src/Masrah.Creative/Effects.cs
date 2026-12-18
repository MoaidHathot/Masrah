using System.Numerics;

namespace Masrah.Creative;

/// <summary>Build once per effect stack. Each stack owns its scratch and temporal history. Time is in seconds.</summary>
public sealed class EffectStack
{
    private readonly List<Action<PixelSurface, float>> passes = [];
    private Vector3[] scratch = [];
    private readonly List<Action> reset = [];
    public EffectStack Add(Action<PixelSurface, float> effect) { passes.Add(effect); return this; }
    public void Reset() { foreach (var clear in reset) clear(); }
    public void Apply(PixelSurface surface, float seconds = 0)
    {
        foreach (var pass in passes) pass(surface, seconds);
    }
    private Vector3[] Buffer(PixelSurface s)
    {
        if (scratch.Length != s.Pixels.Length) scratch = new Vector3[s.Pixels.Length];
        return scratch;
    }
    private EffectStack Map(Func<Vector3, int, int, PixelSurface, float, Vector3> map) => Add((s, t) =>
    {
        for (var y = 0; y < s.Height; y++)
        {
            var row = s.Row(y);
            for (var x = 0; x < row.Length; x++) row[x] = map(row[x], x, y, s, t);
        }
    });
    public EffectStack Bloom(int radius = 3, float threshold = .65f, float intensity = .7f)
        => Add((s, _) => s.Bloom(radius, threshold, intensity));
    public EffectStack Reflect(int horizon, float opacity = .5f, float ripple = 2)
        => Add((s, time) => s.Reflect(horizon, time, opacity, ripple));
    public EffectStack Grade(Vector3 gain, Vector3 bias = default) => Map((v, _, _, _, _) => v * gain + bias);
    public EffectStack Vignette(float strength = .5f) => Map((v, x, y, s, _) =>
    {
        var delta = new Vector2((2 * x + 1f) / s.Width - 1, (2 * y + 1f) / s.Height - 1);
        return v * Math.Clamp(1 - delta.LengthSquared() * strength, 0, 1);
    });
    public EffectStack Crt(float amount = .17f) => Map((v, x, y, _, _) =>
        v * (y % 2 == 0 ? 1 : 1 - amount) * (Vector3.One - new Vector3(amount * .4f) + Channel(x % 3) * (amount * .4f)));
    private static Vector3 Channel(int index) => index switch { 0 => Vector3.UnitX, 1 => Vector3.UnitY, _ => Vector3.UnitZ };
    public EffectStack FilmGrain(float intensity = .05f, int seed = 1) => Map((v, x, y, _, t) =>
        v + new Vector3((Noise(x, y, seed + (int)(t * 24)) - .5f) * intensity));
    public EffectStack Dither(int levels = 4)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(levels, 2);
        int[] matrix = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];
        return Map((v, x, y, _, _) =>
        {
            var p = Vector3.Clamp(v, Vector3.Zero, Vector3.One) * (levels - 1) + new Vector3((matrix[(y & 3) * 4 + (x & 3)] + .5f) / 16);
            return new Vector3((int)p.X, (int)p.Y, (int)p.Z) / (levels - 1);
        });
    }
    public EffectStack Lighting(Vector2 position, Rgb color, float radius, float intensity = 1)
        => Add((s, _) => s.Glow(position.X, position.Y, color.ToVector(), radius, intensity));
    public EffectStack Fog(float start, float end, Rgb color)
    {
        if (end <= start) throw new ArgumentOutOfRangeException(nameof(end));
        return Map((v, x, y, s, _) => Vector3.Lerp(v, color.ToVector(), Math.Clamp((s.Depth[y * s.Width + x] - start) / (end - start), 0, 1)));
    }
    public EffectStack Mask(Func<float, float, float, float> opacity, Rgb background = default)
        => Map((v, x, y, s, t) => Vector3.Lerp(background.ToVector(), v, Math.Clamp(opacity((x + .5f) / s.Width, (y + .5f) / s.Height, t), 0, 1)));
    public EffectStack Dissolve(float duration, int seed = 17)
    {
        if (!(duration > 0)) throw new ArgumentOutOfRangeException(nameof(duration));
        return Map((v, x, y, _, t) => t / duration > Noise(x, y, seed) ? v : Vector3.Zero);
    }
    private static float Noise(int x, int y, int seed)
    {
        var n = unchecked((uint)(x * 374761393 + y * 668265263 + seed * 1274126177));
        n = (n ^ (n >> 13)) * 1274126177u;
        return ((n ^ (n >> 16)) & 0xffff) / 65536f;
    }
    private EffectStack Resample(Func<PixelSurface, Vector3[], int, int, float, Vector3> effect) => Add((s, t) =>
    {
        var original = Buffer(s);
        s.Pixels.CopyTo(original, 0);
        for (var y = 0; y < s.Height; y++)
            for (var x = 0; x < s.Width; x++) s.Pixels[y * s.Width + x] = effect(s, original, x, y, t);
    });
    public EffectStack ChromaticAberration(int shift = 1) => Resample((s, source, x, y, _) =>
        new(source[y * s.Width + Math.Clamp(x - shift, 0, s.Width - 1)].X, source[y * s.Width + x].Y,
            source[y * s.Width + Math.Clamp(x + shift, 0, s.Width - 1)].Z));
    public EffectStack Pixelate(int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        return Resample((s, source, x, y, _) => source[(y - y % size) * s.Width + x - x % size]);
    }
    public EffectStack Distort(Func<Vector2, float, Vector2> inverseMap) => Resample((s, source, x, y, t) =>
    {
        var p = inverseMap(new(x, y), t);
        return source[Math.Clamp((int)MathF.Round(p.Y), 0, s.Height - 1) * s.Width + Math.Clamp((int)MathF.Round(p.X), 0, s.Width - 1)];
    });
    public EffectStack Shadow(int dx, int dy, float opacity = .5f) => Resample((s, source, x, y, _) =>
    {
        var v = source[y * s.Width + x];
        if ((uint)(x - dx) >= s.Width || (uint)(y - dy) >= s.Height) return v;
        var mask = source[(y - dy) * s.Width + x - dx];
        return v * (1 - Math.Clamp(opacity * Vector3.Dot(mask, new(.2126f, .7152f, .0722f)), 0, 1));
    });
    public EffectStack Trails(float persistence = .8f)
    {
        Vector3[] last = [];
        var width = 0;
        reset.Add(() => Array.Clear(last));
        return Add((s, _) =>
        {
            if (last.Length != s.Pixels.Length || width != s.Width) { width = s.Width; last = new Vector3[s.Pixels.Length]; }
            for (var i = 0; i < last.Length; i++) last[i] = s.Pixels[i] = Vector3.Max(s.Pixels[i], last[i] * Math.Clamp(persistence, 0, 1));
        });
    }
    public EffectStack GaussianBlur(float sigma)
    {
        if (!(sigma > 0 && sigma <= 32)) throw new ArgumentOutOfRangeException(nameof(sigma));
        var radius = (int)MathF.Ceiling(3 * sigma);
        var weights = new float[2 * radius + 1];
        for (var i = -radius; i <= radius; i++) weights[i + radius] = MathF.Exp(-.5f * (i / sigma) * (i / sigma));
        var sum = weights.Sum();
        for (var i = 0; i < weights.Length; i++) weights[i] /= sum;
        return Add((s, _) =>
        {
            var tmp = Buffer(s);
            for (var y = 0; y < s.Height; y++)
                for (var x = 0; x < s.Width; x++)
                {
                    var value = Vector3.Zero;
                    for (var i = -radius; i <= radius; i++) value += s.Pixels[y * s.Width + Math.Clamp(x + i, 0, s.Width - 1)] * weights[i + radius];
                    tmp[y * s.Width + x] = value;
                }
            for (var y = 0; y < s.Height; y++)
                for (var x = 0; x < s.Width; x++)
                {
                    var value = Vector3.Zero;
                    for (var i = -radius; i <= radius; i++) value += tmp[Math.Clamp(y + i, 0, s.Height - 1) * s.Width + x] * weights[i + radius];
                    s.Pixels[y * s.Width + x] = value;
                }
        });
    }
}
