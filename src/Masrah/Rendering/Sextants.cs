using System.Numerics;

namespace Masrah;

/// <summary>Six row-major bits. Unicode omits the four shapes available as ordinary block characters.</summary>
public static class Sextants
{
    private static readonly string[] Symbols = Enumerable.Range(0, 64).Select(mask => mask switch
    {
        0 => " ",
        21 => "▌",
        42 => "▐",
        63 => "█",
        _ => char.ConvertFromUtf32(0x1fb00 + mask - 1 - (mask > 21 ? 1 : 0) - (mask > 42 ? 1 : 0))
    }).ToArray();
    public static string Glyph(int mask) => (uint)mask < 64 ? Symbols[mask] : throw new ArgumentOutOfRangeException(nameof(mask));
    public static int Mask(string glyph)
    {
        if (glyph.Length == 1) return glyph[0] switch { ' ' => 0, '▌' => 21, '▐' => 42, '█' => 63, _ => -1 };
        if (glyph.Length != 2 || !char.IsSurrogatePair(glyph, 0)) return -1;
        var offset = char.ConvertToUtf32(glyph, 0) - 0x1fb00;
        return (uint)offset >= 60 ? -1 : offset + 1 + (offset >= 20 ? 1 : 0) + (offset >= 40 ? 1 : 0);
    }
}

public sealed partial class PixelSurface
{
    private void PresentSextants(Canvas canvas, Rect target, int left, int top)
    {
        Span<Vector3> samples = stackalloc Vector3[6];
        for (var y = target.Y; y < target.Bottom; y++)
            for (var x = target.X; x < target.Right; x++)
            {
                var start = (y - top) * 4 * Width + 2 * (x - left);
                // Area-weighted 4→3 vertical resampling, preserving average light.
                for (var i = 0; i < 2; i++)
                {
                    var p = start + i;
                    samples[i] = Vector3.Lerp(Pixels[p], Pixels[p + Width], .25f);
                    samples[i + 2] = Vector3.Lerp(Pixels[p + Width], Pixels[p + 2 * Width], .5f);
                    samples[i + 4] = Vector3.Lerp(Pixels[p + 2 * Width], Pixels[p + 3 * Width], .75f);
                }
                // Use the most distant colors as endpoints, including equal-luminance hues.
                var a = samples[0]; var b = a; float distance = 0;
                for (var i = 0; i < 5; i++) for (var j = i + 1; j < 6; j++)
                {
                    var d = Vector3.DistanceSquared(samples[i], samples[j]);
                    if (d > distance) { distance = d; a = samples[i]; b = samples[j]; }
                }
                if (distance < .00001f) { var flat = ToRgb(a); canvas.SetPixelCell(x, y, ' ', flat, flat); continue; }
                if (Vector3.Dot(b, Vector3.One) < Vector3.Dot(a, Vector3.One)) (a, b) = (b, a);
                int mask = 0, count = 0;
                var bg = Vector3.Zero; var fg = Vector3.Zero;
                for (var i = 0; i < 6; i++)
                {
                    var sample = samples[i];
                    if (Vector3.DistanceSquared(sample, b) < Vector3.DistanceSquared(sample, a)) { mask |= 1 << i; fg += sample; count++; }
                    else bg += sample;
                }
                var symbol = Sextants.Glyph(mask);
                var color = ToRgb(fg / Math.Max(1, count));
                var paper = ToRgb(bg / Math.Max(1, 6 - count));
                canvas.Cells[y * canvas.Width + x] = symbol.Length == 1 ? new Cell(symbol[0], color, paper) : new Cell(' ', color, paper, Cluster: symbol);
            }
    }
}
