using System.Numerics;

namespace Masrah.ThreeD;

/// <summary>Single-scattering sky and exponential height haze. Sun points toward the light.</summary>
public sealed record Atmosphere
{
    public Vector3 Sun { get; init; } = new(.3f, .4f, -.8f);
    public Vector3 Rayleigh { get; init; } = new(.16f, .36f, .75f);
    public Vector3 Sunlight { get; init; } = new(1f, .86f, .64f);
    public float Haze { get; init; } = .025f;
    public float HeightFalloff { get; init; } = .12f;
    public float Anisotropy { get; init; } = .76f;

    public Vector3 Sky(Vector3 direction)
    {
        var sun = Sun / Math.Max(1e-6f, Sun.Length());
        float mu = Math.Clamp(Vector3.Dot(direction, sun), -1, 1);
        float g = Math.Clamp(Anisotropy, -.96f, .96f);
        float mie = (1 - g*g) / MathF.Pow(1 + g*g - 2*g*mu, 1.5f);
        float horizon = MathF.Exp(-5 * Math.Abs(direction.Y));
        float day = Math.Clamp(sun.Y * 3 + .42f, .025f, 1);
        var sky = Rayleigh * (.75f * (1 + mu*mu));
        var dusk = Sunlight * new Vector3(1, .47f, .23f);
        var air = Vector3.Lerp(sky, Vector3.Lerp(dusk, new(.75f, .84f, 1), day), horizon);
        return (air + Sunlight * (.028f * mie + MathF.Pow(Math.Max(0, mu), 1200))) * day;
    }

    internal Vector3 Scatter(Vector3 eye, Vector3 position, Vector3 color)
    {
        var ray = position - eye;
        float distance = ray.Length();
        if (distance < .00001f || Haze <= 0) return color;
        float h = Math.Clamp(HeightFalloff * ray.Y, -40, 40);
        float density = Haze * MathF.Exp(Math.Clamp(-eye.Y * HeightFalloff, -40, 40));
        float opticalDepth = density * distance * (Math.Abs(h) < .001f ? 1 : (1 - MathF.Exp(-h)) / h);
        return Vector3.Lerp(Sky(ray / distance), color, MathF.Exp(-opticalDepth));
    }
}

public sealed partial class World3D
{
    public Atmosphere? Atmosphere { get; set; }

    // GGX distribution, Smith visibility and Schlick Fresnel. glTF color maps
    // are sRGB; normal, occlusion and metallic-roughness textures are linear.
    private Vector3 PhysicallyBased(Material m, Vector3 p, Vector3 n, Vector2 uv, Vector3 tangent, Vector3 bitangent)
    {
        static float Linear(float v) => v <= .04045f ? v / 12.92f : MathF.Pow((v + .055f) / 1.055f, 2.4f);
        static float Srgb(float v) => v <= .0031308f ? 12.92f * v : 1.055f * MathF.Pow(v, 1 / 2.4f) - .055f;
        Vector3 ColorMap(RgbImage? map)
        {
            if (map == null) return Vector3.One;
            var c = map.Sample(uv.X, uv.Y);
            return new(Linear(c.X), Linear(c.Y), Linear(c.Z));
        }
        var eye = Vector3.Normalize(Camera.Position - (Camera.OrthographicHeight.HasValue ? Camera.Target : p));
        if (Vector3.Dot(eye,n) < 0) n = -n;
        if (m.NormalMap is { } normal)
        {
            var t = tangent - n * Vector3.Dot(n, tangent);
            if (t.LengthSquared() > 1e-12f)
            {
                t = Vector3.Normalize(t);
                var b = Vector3.Cross(n,t);
                if (Vector3.Dot(b,bitangent) < 0) b = -b;
                var sample = normal.Sample(uv.X, uv.Y) * 2 - Vector3.One;
                var perturbed = (t * sample.X + b * sample.Y) * m.NormalScale + n * sample.Z;
                if (perturbed.LengthSquared() > 1e-12f) n = Vector3.Normalize(perturbed);
            }
        }
        var mr = m.MetallicRoughnessMap?.Sample(uv.X, uv.Y) ?? Vector3.One;
        float metal = Math.Clamp(m.Metallic * mr.Z, 0, 1), rough = Math.Clamp(m.Roughness * mr.Y, .045f, 1);
        float ao = float.Lerp(1, m.OcclusionMap?.Sample(uv.X, uv.Y).X ?? 1, Math.Clamp(m.OcclusionStrength,0,1));
        var baseColor = m.Color.ToVector() * ColorMap(m.Texture);
        var original = Vector3.Lerp(new(.04f), baseColor, metal);
        var result = Ambient * baseColor * ao + m.Emission * ColorMap(m.EmissionMap);
        float nv = Math.Clamp(Vector3.Dot(n,eye), .001f, 1);
        float a2 = rough * rough * rough * rough;
        float k = (rough + 1) * (rough + 1) / 8;
        foreach (var light in Lights)
        {
            var delta = light.Vector - p;
            var l = light.Local ? delta / Math.Max(1e-6f, delta.Length()) : -light.Vector;
            float nl = Vector3.Dot(n,l);
            if (nl <= 0 || (eye + l).LengthSquared() < 1e-12f || DirectionalShadows && !light.Local && Occluded(p,l)) continue;
            var h = Vector3.Normalize(eye + l);
            float nh = Math.Clamp(Vector3.Dot(n,h),0,1);
            float d = nh * nh * (a2 - 1) + 1;
            float distribution = a2 / (MathF.PI * d * d);
            float visibility = .25f / ((nv * (1-k) + k) * (nl * (1-k) + k));
            var fresnel = Vector3.Lerp(original, Vector3.One, MathF.Pow(1 - Math.Clamp(Vector3.Dot(eye,h),0,1), 5));
            var diffuse = (Vector3.One - fresnel) * (1 - metal) * baseColor / MathF.PI;
            var intensity = light.Local ? light.Color / (1 + delta.LengthSquared()) : light.Color;
            result += (diffuse + fresnel * (visibility * distribution)) * intensity * nl;
        }
        var reflected = Vector3.Reflect(-eye,n);
        var env = EnvironmentMap != null ? EnvironmentColor(reflected) : Atmosphere?.Sky(reflected) ?? default;
        result += original * env * ((1 - rough * .8f) * ao);
        return new(Srgb(result.X), Srgb(result.Y), Srgb(result.Z));
    }
}
