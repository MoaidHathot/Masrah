using System.Xml;
using System.Xml.Linq;
using SkiaSharp;
using Svg.Skia;

namespace Masrah.Media;

/// <summary>Bounded raster, animation and self-contained vector decoder. The host owns
/// access to bytes. SVG is opt-in for trusted local artwork, never inferred from a URL.</summary>
public sealed class SkiaDecoder : IMediaDecoder
{
    public int MaxBytes { get; init; } = 32 * 1024 * 1024;
    public int MaxPixels { get; init; } = 32_000_000;
    public bool AllowLocalSvg { get; init; }
    public bool ContrastCards { get; init; } = true;

    public async ValueTask<byte[]> ReadFileAsync(string path, CancellationToken token = default)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, true);
        if (file.Length <= 0 || file.Length > MaxBytes) throw new InvalidDataException("Invalid media size.");
        var bytes = new byte[checked((int)file.Length)];
        await file.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        return bytes;
    }
    private void Validate(int width, int height)
    {
        if (width is <= 0 or > 65536 || height is <= 0 or > 65536 || (long)width * height > MaxPixels)
            throw new InvalidDataException("Invalid or oversized image dimensions.");
    }
    private bool Vector(byte[] bytes)
    {
        if (bytes.Length == 0 || bytes.Length > MaxBytes) throw new InvalidDataException("Invalid or oversized image.");
        var data = bytes.AsSpan();
        if (data.StartsWith(System.Text.Encoding.UTF8.Preamble)) data = data[3..];
        int i = 0;
        while (i < data.Length && data[i] is 9 or 10 or 13 or 32) i++;
        return i < data.Length && data[i] == '<';
    }
    private SKSvg VectorPicture(byte[] bytes)
    {
        if (!AllowLocalSvg) throw new InvalidDataException("SVG decoding requires explicit opt-in.");
        using var reader = XmlReader.Create(new MemoryStream(bytes, false), new XmlReaderSettings
        { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = Math.Min(MaxBytes, 4_194_304) });
        var xml = XDocument.Load(reader);
        if (xml.Root?.Name.LocalName != "svg") throw new InvalidDataException("Missing SVG root.");
        foreach (var element in xml.Root.DescendantsAndSelf())
        {
            if (element.Name.LocalName is "script" or "foreignObject" or "image" or "feImage" ||
                element.Name.LocalName == "style" && ExternalStyle(element.Value)) throw new InvalidDataException("SVG must be self-contained.");
            foreach (var attr in element.Attributes())
                if (attr.Name.LocalName is "href" or "src" && !attr.Value.StartsWith('#') || ExternalStyle(attr.Value))
                    throw new InvalidDataException("External SVG resources are not supported.");
        }
        var svg = new SKSvg();
        try
        {
            svg.FromSvg(xml.Root.ToString(SaveOptions.DisableFormatting));
            if (svg.Picture?.CullRect is not { Width: > 0, Height: > 0 } bounds || !float.IsFinite(bounds.Width + bounds.Height))
                throw new InvalidDataException("Invalid SVG bounds.");
            return svg;
        }
        catch { svg.Dispose(); throw; }
        static bool ExternalStyle(string value) => value.Contains("@import", StringComparison.OrdinalIgnoreCase) ||
            value.Replace("url(#", "", StringComparison.OrdinalIgnoreCase).Replace("url(data:font/woff2;base64,", "", StringComparison.OrdinalIgnoreCase)
                .Contains("url(", StringComparison.OrdinalIgnoreCase);
    }
    private SKCodec Open(byte[] bytes)
    {
        var codec = SKCodec.Create(new SKMemoryStream(bytes)) ?? throw new InvalidDataException("Unsupported image.");
        try { Validate(codec.Info.Width, codec.Info.Height); return codec; }
        catch { codec.Dispose(); throw; }
    }
    public MediaInfo Probe(byte[] bytes)
    {
        if (Vector(bytes))
        {
            using var svg = VectorPicture(bytes);
            var bounds = svg.Picture!.CullRect;
            return new(Math.Max(1, (int)Math.Ceiling(bounds.Width)), Math.Max(1, (int)Math.Ceiling(bounds.Height)));
        }
        using var codec = Open(bytes);
        return new(codec.Info.Width, codec.Info.Height, Math.Max(1, codec.FrameCount));
    }
    public RgbImage Decode(byte[] bytes, MediaRequest request, CancellationToken cancellationToken = default) =>
        Frames(bytes, request, 1, cancellationToken).First().Image;

    /// <summary>Streams GIF or animated WebP frames. No full-resolution animation list is retained.</summary>
    public IEnumerable<MediaFrame> Frames(byte[] bytes, MediaRequest request, int maxFrames = 1000, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxFrames);
        Validate(request.Width, request.Height);
        if (Vector(bytes))
        {
            using var svg = VectorPicture(bytes);
            var bounds = svg.Picture!.CullRect;
            float scale = Math.Min(request.Width / bounds.Width, request.Height / bounds.Height);
            using var target = new SKBitmap(Math.Max(1, (int)Math.Round(bounds.Width * scale)), Math.Max(1, (int)Math.Round(bounds.Height * scale)));
            using (var c = new SKCanvas(target))
            {
                c.Clear(SKColors.Transparent); c.Scale(scale); c.Translate(-bounds.Left, -bounds.Top); c.DrawPicture(svg.Picture);
            }
            yield return new(Raster(target, request.Paper, ContrastCards), TimeSpan.Zero);
            yield break;
        }
        using var codec = Open(bytes);
        var original = codec.Info;
        double factor = Math.Min(request.Width / (double)original.Width, request.Height / (double)original.Height);
        int w = Math.Max(1, (int)Math.Round(original.Width * factor)), h = Math.Max(1, (int)Math.Round(original.Height * factor));
        int count = Math.Min(Math.Max(1, codec.FrameCount), maxFrames);
        var size = count == 1 && factor < .5 ? codec.GetScaledDimensions((float)factor) : original.Size;
        if (size.Width < w || size.Height < h) size = original.Size;
        Validate(size.Width, size.Height);
        using var decoded = new SKBitmap(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            var status = codec.GetPixels(decoded.Info, decoded.GetPixels(), decoded.RowBytes, new SKCodecOptions(i));
            if (status != SKCodecResult.Success) throw new InvalidDataException($"Image frame {i}: {status}.");
            decoded.NotifyPixelsChanged();
            using var resized = w == decoded.Width && h == decoded.Height ? null : decoded.Resize(new SKImageInfo(w, h),
                new SKSamplingOptions(SKCubicResampler.Mitchell)) ?? throw new InvalidDataException("Unable to resample image.");
            int ms = count > 1 && codec.GetFrameInfo(i, out var info) ? Math.Clamp(info.Duration, 10, 60_000) : 0;
            yield return new(Raster(resized ?? decoded, request.Paper, ContrastCards), TimeSpan.FromMilliseconds(ms));
        }
    }
    public static RgbImage Raster(SKBitmap source, Rgb paper, bool contrast = false)
    {
        using var image = SKImage.FromBitmap(source);
        using var rgba = new SKBitmap(source.Width, source.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        if (!image.ReadPixels(rgba.Info, rgba.GetPixels(), rgba.RowBytes, 0, 0)) throw new InvalidDataException("Cannot read pixels.");
        bool card = false;
        if (contrast && paper.Luminance < .4)
        {
            int clear = 0, opaque = 0; double brightness = 0;
            for (int y = 0; y < rgba.Height; y += Math.Max(1, rgba.Height / 64))
            for (int x = 0; x < rgba.Width; x += Math.Max(1, rgba.Width / 64))
            {
                var c = rgba.GetPixel(x, y);
                if (c.Alpha < 32) clear++;
                else { opaque++; brightness += new Rgb(c.Red, c.Green, c.Blue).Luminance; }
            }
            card = opaque > 0 && clear > .15 * (clear + opaque) && brightness / opaque < .43;
        }
        var raster = RgbImage.FromRgba(rgba.Width, rgba.Height, rgba.GetPixelSpan(), card ? Rgb.Hex(0xf6f8fa) : paper);
        return card ? new(raster.Width, raster.Height, raster.Pixels) : raster;
    }
}

public readonly record struct MediaFrame(RgbImage Image, TimeSpan Duration);

/// <summary>One active stream and one current frame. Use the Stage clock; pausing or
/// resuming does not cause catch-up bursts. Supply a restartable source for looping.</summary>
public sealed class AnimationPlayer(Func<IEnumerable<MediaFrame>> open) : IDisposable
{
    private IEnumerator<MediaFrame>? frames;
    private TimeSpan next;
    public RgbImage? Current { get; private set; }
    public bool Paused { get; set; }
    public bool Loop { get; set; } = true;
    public bool Finished { get; private set; }
    public bool Advance(TimeSpan now)
    {
        if (Finished || Current != null && (Paused || now < next)) return false;
        frames ??= open().GetEnumerator();
        if (!frames.MoveNext())
        {
            frames.Dispose(); frames = null;
            if (!Loop || Current == null || !(frames = open().GetEnumerator()).MoveNext()) { Dispose(); return false; }
        }
        var frame = frames.Current;
        Current = frame.Image; next = now + frame.Duration;
        if (frame.Duration <= TimeSpan.Zero) Dispose();
        return true;
    }
    public void Draw(Frame frame, Rect area)
    {
        if (frame.Canvas.Clip.Intersect(area).IsEmpty) return;
        bool play = !frame.Snapshot && !frame.ReducedMotion && !frame.Paused && !Paused;
        if (Current == null || play) Advance(frame.Time);
        if (Current != null) frame.Image(area, Current);
        if (play && !Finished) frame.RedrawAfter(next - frame.Time);
    }
    public void Dispose() { frames?.Dispose(); frames = null; Finished = true; }
}
