using System.Numerics;

namespace Masrah.Creative;

public enum ParticleStyle { Fire, Smoke, Rain, Snow, Sparks, Fireworks, Bubbles, Leaves, Trail, Dust, Explosion, Splash }
public struct Particle
{
    public Vector2 Position, Velocity;
    public float Age, Lifetime, Radius;
}
public delegate void ParticleUpdate(ref Particle particle, float delta);

/// <summary>Bounded dense particle pool. All positions and velocities use surface samples and seconds.</summary>
public sealed class Emitter
{
    private readonly Particle[] pool;
    private readonly int seed;
    private Random random;
    private double remainder;
    private Rgb[] colors = [Rgb.White];
    public Vector2 Origin { get; set; }
    public Vector2 Spread { get; set; }
    public Vector2 MinVelocity { get; set; } = new(-5, -10);
    public Vector2 MaxVelocity { get; set; } = new(5, 0);
    public Vector2 Gravity { get; set; }
    public float Rate { get; set; } = 50;
    public float MinLife { get; set; } = .5f;
    public float MaxLife { get; set; } = 2;
    public float Radius { get; set; } = 1;
    public float Intensity { get; set; } = 1;
    public bool FadeOut { get; set; } = true;
    public bool Radial { get; set; }
    public ParticleUpdate? CustomUpdate { get; set; }
    public int Count { get; private set; }
    public ReadOnlySpan<Particle> Particles => pool.AsSpan(0, Count);
    public Emitter(int capacity = 2048, int seed = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        pool = new Particle[capacity];
        this.seed = seed;
        random = new(seed);
    }
    public Emitter Colors(params Rgb[] stops)
    {
        if (stops.Length == 0) throw new ArgumentException("At least one color is required.", nameof(stops));
        colors = stops.ToArray();
        return this;
    }
    public static Emitter Preset(ParticleStyle style, int capacity = 2048, int seed = 1)
    {
        var e = new Emitter(capacity, seed);
        switch (style)
        {
            case ParticleStyle.Fire: e.Radius = 2; e.Rate = 100; e.Gravity = new(0, -20); return e.Colors(Rgb.Hex(0xffe678), Rgb.Hex(0xff4300), Rgb.Hex(0x8a0022));
            case ParticleStyle.Smoke: e.Radius = 4; e.Intensity = .16f; e.Gravity = new(4, -5); return e.Colors(Rgb.Hex(0xb5c7dc));
            case ParticleStyle.Rain: e.Spread = new(80, 0); e.MinVelocity = new(-18, 70); e.MaxVelocity = new(-12, 110); e.Rate = 250; return e.Colors(Rgb.Hex(0x77bbff));
            case ParticleStyle.Snow: e.Spread = new(80, 0); e.MinVelocity = new(-3, 9); e.MaxVelocity = new(3, 14); e.MaxLife = 9; break;
            case ParticleStyle.Sparks: e.Gravity = new(0, 35); e.MinVelocity = new(-24, -36); e.MaxVelocity = new(24, -8); return e.Colors(Rgb.White, Rgb.Hex(0xff8511));
            case ParticleStyle.Fireworks: e.Radial = true; e.Rate = 0; e.Gravity = new(0, 16); return e.Colors(Rgb.White, Rgb.Cyan, Rgb.Purple);
            case ParticleStyle.Bubbles: e.Gravity = new(0, -14); e.Spread = new(10, 0); e.Intensity = .4f; e.Radius = 2; return e.Colors(Rgb.Cyan);
            case ParticleStyle.Leaves: e.MinVelocity = new(3, 2); e.MaxVelocity = new(8, 7); e.Gravity = new(0, 3); return e.Colors(Rgb.Hex(0xe5972b), Rgb.Hex(0xbb4200));
            case ParticleStyle.Trail: e.MaxLife = .6f; e.Rate = 140; return e.Colors(Rgb.Cyan, Rgb.Purple);
            case ParticleStyle.Dust: e.Spread = new(50, 30); e.Intensity = .3f; e.Rate = 18; break;
            case ParticleStyle.Explosion: e.Rate = 0; e.Radial = true; e.Radius = 2; return e.Colors(Rgb.White, Rgb.Hex(0xff6600), Rgb.Hex(0x330000));
            case ParticleStyle.Splash: e.Rate = 0; e.Gravity = new(0, 60); e.MinVelocity = new(-26, -40); e.MaxVelocity = new(26, -3); return e.Colors(Rgb.White, Rgb.Cyan);
        }
        return e;
    }
    public void Reset() { Count = 0; remainder = 0; random = new(seed); }
    public void Burst(int count)
    {
        if (!(MinLife > 0 && MaxLife >= MinLife && float.IsFinite(MaxLife))) throw new InvalidOperationException("Invalid particle lifetime.");
        for (var i = 0; i < count && Count < pool.Length; i++)
        {
            var (s, c) = MathF.SinCos(random.NextSingle() * MathF.Tau);
            var velocity = Radial ? new Vector2(c, s) * (10 + 30 * random.NextSingle())
                : MinVelocity + new Vector2(random.NextSingle(), random.NextSingle()) * (MaxVelocity - MinVelocity);
            pool[Count++] = new Particle
            {
                Position = Origin + Spread * new Vector2(2 * random.NextSingle() - 1, 2 * random.NextSingle() - 1),
                Velocity = velocity,
                Radius = Radius,
                Lifetime = MinLife + random.NextSingle() * (MaxLife - MinLife)
            };
        }
    }
    public void Update(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero || !float.IsFinite(Rate) || Rate < 0) throw new ArgumentOutOfRangeException(nameof(elapsed));
        var dt = (float)elapsed.TotalSeconds;
        for (var i = Count - 1; i >= 0; i--)
        {
            ref var p = ref pool[i];
            p.Age += dt;
            if (p.Age >= p.Lifetime) { p = pool[--Count]; continue; }
            p.Position += (p.Velocity + Gravity * (.5f * dt)) * dt;
            p.Velocity += Gravity * dt;
            CustomUpdate?.Invoke(ref p, dt);
        }
        remainder += Rate * elapsed.TotalSeconds;
        Burst((int)Math.Min(pool.Length, remainder));
        remainder %= 1;
    }
    public void Draw(PixelSurface surface) => Draw(surface, Vector2.One);

    /// <summary>Keep the simulation in logical coordinates as the artwork resolution changes.</summary>
    public void Draw(PixelSurface surface, Vector2 scale)
    {
        float size = Math.Min(scale.X, scale.Y);
        foreach (ref readonly var p in Particles)
        {
            var age = p.Age / p.Lifetime;
            var index = age * (colors.Length - 1);
            var i = (int)index;
            var tint = Vector3.Lerp(colors[i].ToVector(), colors[Math.Min(i + 1, colors.Length - 1)].ToVector(), index - i);
            surface.Glow(p.Position.X * scale.X, p.Position.Y * scale.Y, tint, p.Radius * size, Intensity * (FadeOut ? 1 - age : 1));
        }
    }
}
