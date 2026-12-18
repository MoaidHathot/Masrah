using System.Numerics;
using System.Runtime.InteropServices;

namespace Masrah.Examples;

// One draw list per animation frame, not one WebAssembly interop call per shape.
// Float32 represents every RGB24 value exactly. The backdrop is sent once per light change.
internal sealed class DrawList
{
    private float[] data = new float[8192];
    private int count;
    public void Clear() => count = 0;
    public void Write(params ReadOnlySpan<float> values)
    {
        if (count + values.Length > data.Length) Array.Resize(ref data, Math.Max(count + values.Length, data.Length * 2));
        values.CopyTo(data.AsSpan(count));
        count += values.Length;
    }
    public byte[] Packet() => MemoryMarshal.AsBytes(data.AsSpan(0, count)).ToArray();
}

internal readonly partial struct Plate
{
    // Only installed for the duration of the synchronous, single-threaded scene paint.
    // The guide's thumbnails use the regular pixel target, even in vector mode.
    [ThreadStatic] internal static DrawList? Target;
    partial void CapturePolygon(ReadOnlySpan<Vector2> points, int color, ref bool sent)
    {
        if (Target is not { } list) return;
        list.Write(points.Length, color, bottom);
        foreach (var p in points) list.Write(p.X, p.Y);
        sent = true;
    }
    partial void CaptureRect(Vector2 a, Vector2 b, int color, ref bool sent)
    {
        if (Target is not { } list) return;
        list.Write(0, color, a.X, a.Y, b.X - a.X, b.Y - a.Y, 1);
        sent = true;
    }
    partial void CaptureLight(Vector2 center, float radius, int color, float strength, ref bool sent)
    {
        if (Target is not { } list) return;
        list.Write(1, color, center.X, center.Y, radius, strength);
        sent = true;
    }
    partial void CaptureRipple(Vector2 start, float end, Vector3 color, float opacity, ref bool sent)
    {
        if (Target is not { } list) return;
        var c = Rgb.FromVector(color);
        list.Write(0, c.R * 65536 + c.G * 256 + c.B, start.X, start.Y, end - start.X, .45f, opacity);
        sent = true;
    }
}

public sealed partial class Soundings
{
    internal bool VectorMode { get; set; } = true;
    internal DrawList? Vectors { get; private set; }
    private readonly DrawList batch = new();
    private Bay? browserBay;
    partial void DrawVectors(Frame frame, double seconds, bool dark, bool showers, ref bool rendered)
    {
        Vectors = null;
        if (!VectorMode || frame.Diagnostics.Inspecting || frame.Diagnostics.XRay || frame.Diagnostics.ShowStats) return;
        bay = browserBay ??= new Bay(160, 45);
        batch.Clear();
        try
        {
            Plate.Target = batch;
            bay.VectorFrame(batch, (float)depth, seconds, dark, showers, ping, (float)(frame.Seconds - pingAt));
        }
        finally { Plate.Target = null; }
        Vectors = batch;
        frame.Canvas.ClearTransparent();
        frame.Canvas.Fill(frame.Bounds.Row(frame.Bounds.Height - 2, 2), frame.Theme.Background);
        rendered = true;
    }
}

internal sealed partial class Bay
{
    partial void BeginSkyline() => Plate.Target?.Write(-2);
    public void VectorFrame(DrawList list, float depth, double seconds, bool night, bool rain, Vector2 ping, float age)
    {
        var phase = (float)(seconds % 20 * Math.Tau / 20);
        var shift = 22 * Math.Clamp((depth - .22f) / .78f, 0, 1) + Math.Max(0, depth - 1) * 104;
        waterline = 198 - 104 * depth;
        list.Write(shift, waterline, phase, (float)seconds, night ? 1 : 0, rain ? 1 : 0, ping.X, ping.Y, age);
        if (dark != night)
        {
            list.Write(-1);
            PaintSeattle(night);
            list.Write(-3);
            dark = night;
        }
        pen ??= new Sketch(land);
        Animal = Calf = Plane = DistantPlane = Boat = Mountain = Tower = Breach = default;
        if (waterline > -4)
        {
            var skip = (int)MathF.Round(shift);
            list.Write(-4);
            FarFlight(pen, seconds, phase, skip);
            list.Write(-5);
            Harbor(pen, skip, phase, night, rain, vectors: true);
            list.Write(-6);
            Sky(pen, phase, shift, seconds, night);
        }
        if (waterline < 184)
        {
            list.Write(-7);
            Pod(pen, phase, waterline, night);
        }
    }
}
