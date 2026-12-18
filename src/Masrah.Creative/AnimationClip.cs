using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Masrah.Creative;

public enum Shape { Disc, Box, Star, Triangle, Photo, Ring, Diamond }
public enum KeyCurve { Smooth, Linear, Hold, EaseOut }
public readonly record struct Pose(float X, float Y, float Size, float Angle = 0, float Opacity = 1, float Glow = 0)
{
    internal static Pose Mix(Pose a, Pose b, float p) => new(float.Lerp(a.X, b.X, p), float.Lerp(a.Y, b.Y, p),
        float.Lerp(a.Size, b.Size, p), float.Lerp(a.Angle, b.Angle, p), float.Lerp(a.Opacity, b.Opacity, p), float.Lerp(a.Glow, b.Glow, p));
}

public sealed class AnimationLayer
{
    public string Name { get; set; } = "Layer";
    public Shape Shape { get; set; }
    public KeyCurve Curve { get; set; }
    public Rgb Color { get; set; } = Rgb.White;
    public bool Visible { get; set; } = true;
    public SortedDictionary<int, Pose> Keys { get; init; } = [];
    public RgbImage? Image { get; set; }
    public AnimationLayer At(int tick, Pose value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tick);
        if (!float.IsFinite(value.X + value.Y + value.Size + value.Angle + value.Opacity + value.Glow) || value.Size <= 0)
            throw new ArgumentException("Keyframes require finite transforms and a positive size.", nameof(value));
        Keys[tick] = value;
        return this;
    }
    public Pose Sample(double tick)
    {
        var previous = -1;
        Pose start = new(160, 90, 20);
        foreach (var (next, pose) in Keys)
        {
            if (next >= tick)
            {
                if (previous < 0 || next == tick) return pose;
                var t = (tick - previous) / (next - previous);
                return Pose.Mix(start, pose, (float)(Curve switch
                {
                    KeyCurve.Linear => t,
                    KeyCurve.Hold => 0,
                    KeyCurve.EaseOut => Easing.CubicOut(t),
                    _ => Easing.Smooth(t)
                }));
            }
            previous = next;
            start = pose;
        }
        return start;
    }
    private static readonly Vector2[] Star = Enumerable.Range(0, 10).Select(i =>
        new Vector2(MathF.Sin(i * MathF.PI / 5), -MathF.Cos(i * MathF.PI / 5)) * (i % 2 == 0 ? 1 : .42f)).ToArray();
    private static readonly Vector2[] Ring = Enumerable.Range(0, 40).Select(i =>
        new Vector2(MathF.Sin(i * MathF.Tau / 40), MathF.Cos(i * MathF.Tau / 40))).ToArray();

    public bool Contains(Vector2 point, double tick)
    {
        var p = Sample(tick);
        if (!Visible || p.Opacity <= 0) return false;
        var v = Vector2.Transform((point - new Vector2(p.X, p.Y)) / p.Size, Matrix3x2.CreateRotation(-p.Angle));
        var x = MathF.Abs(v.X);
        var y = MathF.Abs(v.Y);
        switch (Shape)
        {
            case Shape.Box: return x <= 1 && y <= 1;
            case Shape.Triangle: return y <= 1 && 2 * x <= v.Y + 1;
            case Shape.Diamond: return x + y <= 1;
            case Shape.Ring: return v.Length() is >= .86f and <= 1.14f;
            case Shape.Photo:
                if (Image is not { } image) return false;
                var size = Math.Max(image.Width, image.Height);
                return x * size <= image.Width && y * size <= image.Height;
            case Shape.Star:
                var inside = false;
                var a = Star[^1];
                foreach (var b in Star)
                {
                    if ((a.Y > v.Y) != (b.Y > v.Y) && v.X < (b.X - a.X) * (v.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
                    a = b;
                }
                return inside;
            default: return v.LengthSquared() <= 1;
        }
    }

    internal void Paint(Drawing2D graphics, double tick)
    {
        if (!Visible) return;
        var p = Sample(tick);
        using var saved = graphics.Save();
        graphics.Translate(p.X, p.Y);
        graphics.Rotate(p.Angle);
        graphics.Scale(p.Size);
        if (p.Glow > 0) graphics.Glow(0, 0, 2.5f, Color, p.Glow * p.Opacity);
        switch (Shape)
        {
            case Shape.Disc: graphics.FillCircle(0, 0, 1, Color, p.Opacity); break;
            case Shape.Box: graphics.Fill([new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)], Color, p.Opacity); break;
            case Shape.Triangle: graphics.Fill([new(0, -1), new(1, 1), new(-1, 1)], Color, p.Opacity); break;
            case Shape.Star: graphics.Fill(Star, Color, p.Opacity); break;
            case Shape.Diamond: graphics.Fill([new(0, -1), new(1, 0), new(0, 1), new(-1, 0)], Color, p.Opacity); break;
            case Shape.Ring: graphics.Stroke(Ring, Color, .24f, closed: true, opacity: p.Opacity); break;
            case Shape.Photo when Image is { } image:
                var scale = 2f / Math.Max(image.Width, image.Height);
                graphics.Surface.Blit(image, Matrix3x2.CreateTranslation(-image.Width / 2f, -image.Height / 2f) *
                    Matrix3x2.CreateScale(scale) * graphics.Transform, p.Opacity);
                break;
        }
    }

    internal sealed class ImageConverter : JsonConverter<RgbImage>
    {
        public override RgbImage Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var doc = JsonDocument.ParseValue(ref reader);
            var e = doc.RootElement;
            return new RgbImage(e.GetProperty("Width").GetInt32(), e.GetProperty("Height").GetInt32(), e.GetProperty("RGB").GetBytesFromBase64());
        }
        public override void Write(Utf8JsonWriter writer, RgbImage value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            writer.WriteNumber("Width", value.Width);
            writer.WriteNumber("Height", value.Height);
            writer.WriteBase64String("RGB", value.Pixels);
            writer.WriteEndObject();
        }
    }
}

/// <summary>320×180 logical stage. Keys are integral ticks; playback supports fractional samples.</summary>
public sealed class AnimationClip
{
    public int Frames { get; init; } = 120;
    public int Fps { get; init; } = 12;
    public Rgb Background { get; set; } = Rgb.Hex(0x08132e);
    public Rgb? Horizon { get; set; }
    public List<AnimationLayer> Layers { get; init; } = [];
    public AnimationLayer Add(string name, Shape shape, Rgb color)
    {
        var item = new AnimationLayer { Name = name, Shape = shape, Color = color };
        Layers.Add(item);
        return item;
    }
    public void Paint(Drawing2D graphics, double tick)
    {
        graphics.Surface.Clear(Background.ToVector());
        if (Horizon is { } horizon)
        {
            for (var y = 0; y < graphics.Surface.Height; y++)
                graphics.Surface.Row(y).Fill(Vector3.Lerp(Background.ToVector(), horizon.ToVector(), y / (float)graphics.Surface.Height));
        }
        graphics.ViewBox(0, 0, 320, 180);
        foreach (var layer in Layers) layer.Paint(graphics, tick);
    }
    private static readonly JsonSerializerOptions Options = new() { Converters = { new AnimationLayer.ImageConverter() } };
    public string Save() => JsonSerializer.Serialize(this, Options);
    public static AnimationClip Load(string json)
    {
        var clip = JsonSerializer.Deserialize<AnimationClip>(json, Options);
        if (clip is not { Frames: >= 1 and <= 3600, Fps: >= 1 and <= 120, Layers.Count: <= 128 })
            throw new JsonException("Invalid frame, rate or layer count.");
        foreach (var layer in clip.Layers)
        {
            if (layer?.Keys == null || layer.Name == null || !Enum.IsDefined(layer.Shape) || !Enum.IsDefined(layer.Curve)) throw new JsonException("Invalid layer.");
            foreach (var (key, p) in layer.Keys)
                if (key < 0 || key > clip.Frames || p.Size <= 0 || p.Size > 10000 || !float.IsFinite(p.X + p.Y + p.Size + p.Angle + p.Glow + p.Opacity))
                    throw new JsonException("Invalid pose.");
        }
        return clip;
    }
    /// <summary>Generates normal project source. Reference the matching Masrah.Creative version.</summary>
    public string GenerateCSharp()
    {
        static string Number(float n) => n.ToString("R", CultureInfo.InvariantCulture) + "f";
        static string Color(Rgb c) => $"Rgb.Hex(0x{c.R:X2}{c.G:X2}{c.B:X2})";
        var source = new StringBuilder("using Masrah;\nusing Masrah.Creative;\n\n");
        source.Append($"var clip = new AnimationClip {{ Frames = {Frames}, Fps = {Fps}, Background = {Color(Background)} }};\n");
        if (Horizon is { } horizon) source.Append($"clip.Horizon = {Color(horizon)};\n");
        for (var i = 0; i < Layers.Count; i++)
        {
            var layer = Layers[i];
            source.Append($"var layer{i} = clip.Add({JsonSerializer.Serialize(layer.Name)}, Shape.{layer.Shape}, {Color(layer.Color)});\n");
            if (!layer.Visible) source.Append($"layer{i}.Visible = false;\n");
            if (layer.Curve != KeyCurve.Smooth) source.Append($"layer{i}.Curve = KeyCurve.{layer.Curve};\n");
            if (layer.Image is { } image)
                source.Append($"layer{i}.Image = new RgbImage({image.Width}, {image.Height}, System.Convert.FromBase64String(\"{Convert.ToBase64String(image.Pixels)}\"));\n");
            foreach (var (at, key) in layer.Keys)
                source.Append($"layer{i}.At({at}, new Pose({Number(key.X)}, {Number(key.Y)}, {Number(key.Size)}, {Number(key.Angle)}, {Number(key.Opacity)}, {Number(key.Glow)}));\n");
        }
        source.Append("\nreturn await Stage.RunAsync(f =>\n{\n    f.Draw2D(f.Bounds, g => clip.Paint(g, f.Seconds * clip.Fps % clip.Frames));\n    f.RequestNextFrame();\n});\n");
        return source.ToString();
    }
}
