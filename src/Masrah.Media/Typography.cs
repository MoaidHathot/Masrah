using System.Text;
using Masrah.Globalization;
using SkiaSharp;
using HB = HarfBuzzSharp;

namespace Masrah.Media;

public sealed record TypeStyle(string Family = "sans-serif", float Pixels = 28, bool Bold = false, float Angle = 0,
    Direction Direction = Direction.Auto, bool Transparent = true);
public enum TypeTransport { Cells, ScaledCells, Raster }

/// <summary>Reusable owner-thread shaper. HarfBuzz positions glyphs in logical runs;
/// ICU supplies the visual order of runs. Missing faces fall back through the OS font manager.</summary>
public sealed class Typography : IDisposable
{
    private sealed class FontFace : IDisposable
    {
        public readonly SKFont Font;
        private readonly HB.Font? shaper;
        public FontFace(SKTypeface face, float size)
        {
            Font = new(face, size) { Edging = SKFontEdging.Antialias };
            using var stream = face.OpenStream(out int index);
            if (stream is not { Length: > 0 and <= 33554432 }) return;
            var bytes = new byte[stream.Length];
            if (stream.Read(bytes, bytes.Length) != bytes.Length) return;
            using var input = new MemoryStream(bytes, false);
            using var blob = HB.Blob.FromStream(input);
            using var hbFace = new HB.Face(blob, index);
            shaper = new(hbFace);
            shaper.SetFunctionsOpenType(); shaper.SetScale((int)(size * 64), (int)(size * 64));
        }
        public float Draw(SKCanvas canvas, string text, float x, float y, bool rtl, SKPaint paint)
        {
            if (shaper == null)
            {
                canvas.DrawText(text, x, y, SKTextAlign.Left, Font, paint);
                return Font.MeasureText(text);
            }
            using var buffer = new HB.Buffer();
            buffer.AddUtf16(text); buffer.GuessSegmentProperties();
            buffer.Direction = rtl ? HB.Direction.RightToLeft : HB.Direction.LeftToRight;
            shaper.Shape(buffer);
            var infos = buffer.GetGlyphInfoSpan(); var positions = buffer.GetGlyphPositionSpan();
            var glyphs = new ushort[infos.Length]; var points = new SKPoint[infos.Length];
            float dx = 0;
            for (int i = 0; i < infos.Length; i++)
            {
                var p = positions[i]; glyphs[i] = (ushort)infos[i].Codepoint;
                points[i] = new(dx + p.XOffset / 64f, -p.YOffset / 64f); dx += p.XAdvance / 64f;
            }
            if (glyphs.Length > 0)
            {
                using var builder = new SKTextBlobBuilder();
                builder.AddPositionedRun(glyphs, Font, points);
                using var blob = builder.Build();
                canvas.DrawText(blob, x, y, paint);
            }
            return dx;
        }
        public void Dispose() { Font.Dispose(); shaper?.Dispose(); }
    }
    private readonly record struct Key(string Text, TypeStyle Style, int Width, int Height, Rgb Ink, Rgb Paper);
    private readonly ResourceCache<Key, RgbImage> cache;
    private readonly Dictionary<(string, float, bool, int), FontFace> faces = [];
    public CacheStats Stats => cache.Stats;
    public Typography(ResourceBudget? budget = null) => cache = new(budget ?? new(16 * 1024 * 1024));
    private FontFace Face(TypeStyle style, int code = -1)
    {
        var key = (style.Family, style.Pixels, style.Bold, code);
        if (faces.TryGetValue(key, out var font)) return font;
        if (faces.Count >= 12)
        {
            var victim = faces.First(); faces.Remove(victim.Key); victim.Value.Dispose();
        }
        var weight = style.Bold ? SKFontStyle.Bold : SKFontStyle.Normal;
        using var face = (code == -1 ? null : SKFontManager.Default.MatchCharacter(style.Family, weight, null, code))
            ?? SKTypeface.FromFamilyName(style.Family, weight) ?? SKTypeface.Default;
        return faces[key] = new(face, style.Pixels);
    }

    public RgbImage Rasterize(string text, int width, int height, Rgb ink, Rgb paper, TypeStyle? style = null)
    {
        style ??= new();
        if (style.Pixels is not (>= 1 and <= 2048) || !float.IsFinite(style.Angle) || width < 1 || height < 1 ||
            (long)width * height > 16_777_216 || width > 16384 || height > 16384 || text.Length > 16384)
            throw new ArgumentOutOfRangeException(nameof(width));
        text = DisplayText.Sanitize(text);
        var key = new Key(text, style, width, height, ink, paper);
        if (cache.TryGet(key, out var cached)) return cached;
        using var bitmap = new SKBitmap(width, height);
        using var paint = new SKPaint { Color = new(ink.R, ink.G, ink.B), IsAntialias = true };
        using var record = new SKPictureRecorder();
        var recorder = record.BeginRecording(new(-1_000_000, -8192, 40_000_000, 8192));
        var layout = Bidi.Layout(text, style.Direction);
        float x = 0;
        for (int i = 0; i < layout.Clusters.Count;)
        {
            var cluster = layout.Clusters[i++];
            int first = cluster.LogicalIndex, last = first + cluster.Text.Length;
            var primary = Face(style);
            var font = primary.Font.ContainsGlyphs(text.AsSpan(first, last - first)) ? primary : Face(style, char.ConvertToUtf32(text, first));
            while (i < layout.Clusters.Count)
            {
                var next = layout.Clusters[i];
                if (next.Reversed != cluster.Reversed || (next.Reversed ? next.LogicalIndex + next.Text.Length != first : next.LogicalIndex != last) ||
                    !font.Font.ContainsGlyphs(text.AsSpan(next.LogicalIndex, next.Text.Length))) break;
                first = Math.Min(first, next.LogicalIndex); last = Math.Max(last, next.LogicalIndex + next.Text.Length); i++;
            }
            x += font.Draw(recorder, text[first..last], x, 0, cluster.Reversed, paint);
        }
        using var picture = record.EndRecording();
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(style.Transparent ? SKColors.Transparent : new(paper.R, paper.G, paper.B));
            var metrics = Face(style).Font.Metrics;
            float h = metrics.Descent - metrics.Ascent, angle = style.Angle * MathF.PI / 180;
            float c = Math.Abs(MathF.Cos(angle)), s = Math.Abs(MathF.Sin(angle));
            float scale = Math.Min(1, Math.Min(width / Math.Max(1, x * c + h * s), height / Math.Max(1, x * s + h * c)));
            canvas.Translate(width / 2f, height / 2f); canvas.RotateDegrees(style.Angle); canvas.Scale(scale);
            canvas.Translate(-x / 2f, -(metrics.Ascent + metrics.Descent) / 2f);
            canvas.DrawPicture(picture);
        }
        var result = SkiaDecoder.Raster(bitmap, paper);
        cache.Put(key, result, result.StorageBytes + text.Length * 2L);
        return result;
    }

    public TypeTransport Draw(Frame frame, string id, Rect area, string value, TypeStyle? style = null,
        bool selectText = false, Rgb? ink = null, Rgb? paper = null)
    {
        var grid = frame.Canvas; var text = DisplayText.Sanitize(value);
        var fg = ink ?? frame.Theme.Text; var bg = paper ?? frame.Theme.Background;
        if (area.IsEmpty || area.Intersect(grid.Clip).IsEmpty) return TypeTransport.Cells;
        frame.Semantics?.Add(id, Role.Text, text, area);
        if (!selectText && style == null && frame.Reports?.TextSizing?.Scale == true && area.Height >= 2 &&
            2 * DisplayText.Width(text) <= area.Width && grid.TryScaledText(area.X, area.Y, text, 2, fg, bg)) return TypeTransport.ScaledCells;
        var cell = frame.CellSize ?? new CellPixels(10, 20);
        var pixels = new Rect(0, 0, area.Width * cell.Width, area.Height * cell.Height);
        int limit = frame.NativeProtocol is ImageProtocol.Kitty or ImageProtocol.ITerm2 ? ImageGeometry.RasterLimit : ImageGeometry.SixelLimit;
        grid.Occlude(area);
        frame.Text(area, text, fg, style?.Bold == true ? CellStyle.Bold : CellStyle.None);
        if (selectText || !grid.NativeImages || grid.Ascii || pixels.Width > limit || pixels.Height > limit ||
            text.Length > 16384 || area.Intersect(grid.Clip) != area) return TypeTransport.Cells;
        var image = Rasterize(text, pixels.Width, pixels.Height, fg, bg, style);
        grid.Images.Add(new(area.X, area.Y, area.Width, area.Height, image, ImageFit.Stretch, bg));
        return TypeTransport.Raster;
    }
    public void Dispose() { foreach (var font in faces.Values) font.Dispose(); faces.Clear(); cache.Clear(); }
}
