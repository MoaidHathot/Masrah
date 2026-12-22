using System.Numerics;
using System.Runtime.InteropServices;

namespace Masrah;

public enum ImageFit
{
    Cover, Contain, Stretch,
    /// <summary>Stretch pixel art using nearest neighbors, or let a capable terminal scale the source.</summary>
    FastStretch
}

/// <summary>An immutable, tightly packed, row-major RGB24 image. Reuse it across frames.</summary>
public sealed class RgbImage
{
    private static long nextId;
    private readonly byte[] data;
    private byte[]? rgba;
    private (Rect Area, RgbImage Image)? lastCrop;
    private (Rect Area, RgbImage Image)? otherCrop;
    private readonly Dictionary<(int, int, ImageFit, Rgb), RgbImage> scaled = [];
    private int retainedBytes;

    public RgbImage(int width, int height, ReadOnlySpan<byte> pixels)
    {
        if (width < 1 || height < 1 || (long)width * height > int.MaxValue / 3 || pixels.Length != width * height * 3)
            throw new ArgumentException("Expected width × height RGB24 pixels.", nameof(pixels));
        Width = width;
        Height = height;
        data = pixels.ToArray();
    }

    // Resampling fills every byte before publishing the image. Only the public
    // constructor needs to make a defensive copy of somebody else's pixels.
    private RgbImage(int width, int height)
    {
        Width = width;
        Height = height;
        data = GC.AllocateUninitializedArray<byte>(checked(width * height * 3));
    }

    public long Id { get; } = Interlocked.Increment(ref nextId);
    public int Width { get; }
    public int Height { get; }
    public ReadOnlySpan<byte> Pixels => data;
    internal ReadOnlySpan<byte> Rgba => rgba;

    /// <summary>Unpremultiplied RGBA at final display resolution. RGB sampling, resizing and
    /// Sixel use the matte composite; pixel-exact Kitty/iTerm2 placements retain transparency.</summary>
    public static RgbImage FromRgba(int width, int height, ReadOnlySpan<byte> pixels, Rgb matte)
    {
        if (width < 1 || height < 1 || (long)width * height > int.MaxValue / 4 || pixels.Length != width * height * 4)
            throw new ArgumentException("Expected width × height RGBA pixels.", nameof(pixels));
        var image = new RgbImage(width, height);
        bool opaque = true;
        for (int i = 0, j = 0; i < pixels.Length; i += 4, j += 3)
        {
            int a = pixels[i + 3];
            opaque &= a == 255;
            image.data[j] = (byte)((pixels[i] * a + matte.R * (255 - a) + 127) / 255);
            image.data[j + 1] = (byte)((pixels[i + 1] * a + matte.G * (255 - a) + 127) / 255);
            image.data[j + 2] = (byte)((pixels[i + 2] * a + matte.B * (255 - a) + 127) / 255);
        }
        if (!opaque) image.rgba = pixels.ToArray();
        return image;
    }

    /// <summary>A pixel rectangle. Retain at most two windows (the same image may be clipped
    /// at both page edges), never a copy for every scroll position.</summary>
    public RgbImage Crop(Rect area)
    {
        if (area.IsEmpty || area.X < 0 || area.Y < 0 || area.X > Width - area.Width || area.Y > Height - area.Height)
            throw new ArgumentOutOfRangeException(nameof(area));
        if (area.Width == Width && area.Height == Height) return this;
        lock (scaled)
        {
            if (lastCrop is { } last && last.Area == area) return last.Image;
            if (otherCrop is { } other && other.Area == area) { (lastCrop, otherCrop) = (otherCrop, lastCrop); return other.Image; }
            var result = Fragment(area, null);
            if (rgba != null)
            {
                int stride = area.Width * 4;
                result.rgba = GC.AllocateUninitializedArray<byte>(area.Height * stride);
                for (int y = 0; y < area.Height; y++)
                    rgba.AsSpan(((area.Y + y) * Width + area.X) * 4, stride).CopyTo(result.rgba.AsSpan(y * stride));
            }
            otherCrop = lastCrop is { } prior && prior.Image.data.Length <= 4 * 1024 * 1024 ? prior : null;
            lastCrop = (area, result);
            return result;
        }
    }

    // Adjacent pieces of a changing picture may remain still. Compare the
    // visible pixels and preserve the previous placement identity when possible.
    internal RgbImage Fragment(Rect crop, RgbImage? previous)
    {
        int stride = crop.Width * 3;
        if (previous != null && previous.Width == crop.Width && previous.Height == crop.Height)
        {
            int row = 0;
            while (row < crop.Height && Source(row).SequenceEqual(previous.Pixels.Slice(row * stride, stride))) row++;
            if (row == crop.Height) return previous;
        }
        var image = new RgbImage(crop.Width, crop.Height);
        for (int y = 0; y < crop.Height; y++) Source(y).CopyTo(image.data.AsSpan(y * stride));
        return image;
        ReadOnlySpan<byte> Source(int y) => Pixels.Slice(((y + crop.Y) * Width + crop.X) * 3, stride);
    }

    /// <summary>Capture a procedural surface as an immutable RGB24 image at its original sample
    /// resolution. The optional crop is in pixels, not terminal cells. Reuse the result while the art is unchanged.</summary>
    public static RgbImage FromSurface(PixelSurface surface, Rect? crop = null)
    {
        ArgumentNullException.ThrowIfNull(surface);
        var area = crop ?? new Rect(0, 0, surface.Width, surface.Height);
        if (area.IsEmpty || area.X < 0 || area.Y < 0 || area.X > surface.Width - area.Width || area.Y > surface.Height - area.Height)
            throw new ArgumentOutOfRangeException(nameof(crop));
        return Capture(surface, area, null);
    }

    // Compare the actual RGB24 result, including clipping and rounding. A tile
    // gets a new identity and storage only at its first changed row. The tile
    // path bounds the scratch row at the maximum transport width (4096 pixels).
    internal static RgbImage Capture(PixelSurface surface, Rect area, RgbImage? previous)
    {
        int stride = area.Width * 3, offset = 0;
        RgbImage? image = previous is null ? new RgbImage(area.Width, area.Height) : null;
        Span<byte> scratch = previous is null ? [] : stackalloc byte[stride];
        for (int y = area.Y; y < area.Bottom; y++)
        {
            var row = image is null ? scratch : image.data.AsSpan(offset, stride);
            Pack(surface.Row(y).Slice(area.X, area.Width), row);
            if (image is null && !row.SequenceEqual(previous!.Pixels.Slice(offset, stride)))
            {
                image = new RgbImage(area.Width, area.Height);
                previous.Pixels[..offset].CopyTo(image.data);
                row.CopyTo(image.data.AsSpan(offset));
            }
            offset += stride;
        }
        return image ?? previous!;
    }

    private static void Pack(ReadOnlySpan<Vector3> pixels, Span<byte> destination)
    {
        // Vector3 is already interleaved RGB. Round and saturate four vectors
        // of channels at a time, with the same ties-to-even rule as Rgb.FromVector.
        var channels = MemoryMarshal.Cast<Vector3, float>(pixels);
        static Vector<int> Quantize(ReadOnlySpan<float> values) => Vector.Clamp(
            Vector.ConvertToInt32(Vector.Round(new Vector<float>(values) * 255f)), Vector<int>.Zero, new(255));
        int i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            int n = Vector<float>.Count;
            for (; i <= channels.Length - 4 * n; i += 4 * n)
            {
                var a = Vector.Narrow(Quantize(channels[i..]), Quantize(channels[(i + n)..]));
                var b = Vector.Narrow(Quantize(channels[(i + 2 * n)..]), Quantize(channels[(i + 3 * n)..]));
                Vector.AsVectorByte(Vector.Narrow(a, b)).CopyTo(destination[i..]);
            }
        }
        for (; i < channels.Length; i++) destination[i] = (byte)Math.Clamp((int)MathF.Round(channels[i] * 255f), 0, 255);
    }

    public Rgb GetPixel(int x, int y)
    {
        if ((uint)x >= Width || (uint)y >= Height) throw new ArgumentOutOfRangeException();
        var offset = (y * Width + x) * 3;
        return new(data[offset], data[offset + 1], data[offset + 2]);
    }

    public Vector3 Sample(float u, float v)
    {
        var x = Math.Clamp(u * (Width - 1), 0, Width - 1);
        var y = Math.Clamp(v * (Height - 1), 0, Height - 1);
        var left = (int)x;
        var top = (int)y;
        var right = Math.Min(Width - 1, left + 1);
        var bottom = Math.Min(Height - 1, top + 1);
        return Vector3.Lerp(Vector3.Lerp(GetPixel(left, top).ToVector(), GetPixel(right, top).ToVector(), x - left),
            Vector3.Lerp(GetPixel(left, bottom).ToVector(), GetPixel(right, bottom).ToVector(), x - left), y - top);
    }

    public Rgb Average
    {
        get
        {
            var pixel = Resize(1, 1, ImageFit.Stretch);
            return pixel.GetPixel(0, 0);
        }
    }

    public RgbImage Cover(int width, int height) => Resize(width, height, ImageFit.Cover);

    /// <summary>Scale to fit within a box without adding matte pixels.</summary>
    public RgbImage Fit(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var scale = Math.Min((double)width / Width, (double)height / Height);
        // Once the aspect-correct dimensions have been rounded, sample the entire
        // source. Cover would silently discard the edges of a thin panorama.
        return Resize(Math.Max(1, (int)Math.Round(Width * scale)), Math.Max(1, (int)Math.Round(Height * scale)), ImageFit.Stretch);
    }

    public RgbImage Resize(int width, int height, ImageFit fit = ImageFit.Contain, Rgb matte = default)
    {
        if (width is < 1 or > ImageGeometry.RasterLimit || height is < 1 or > ImageGeometry.RasterLimit) throw new ArgumentOutOfRangeException();
        if (width == Width && height == Height) return this;
        var key = (width, height, fit, fit == ImageFit.Contain ? matte : default);
        lock (scaled)
            if (scaled.TryGetValue(key, out var cached)) return cached;

        var sx = Width / (double)width;
        var sy = Height / (double)height;
        if (fit == ImageFit.Cover) sx = sy = Math.Min(sx, sy);
        if (fit == ImageFit.Contain) sx = sy = Math.Max(sx, sy);
        var result = new RgbImage(width, height);
        var output = result.data;
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var cx = Width * 0.5 + (x + 0.5 - width * 0.5) * sx;
            var cy = Height * 0.5 + (y + 0.5 - height * 0.5) * sy;
            var color = matte;
            if (fit == ImageFit.FastStretch)
                color = GetPixel((int)((2 * x + 1L) * Width / (2 * width)), (int)((2 * y + 1L) * Height / (2 * height)));
            else if (cx >= 0 && cy >= 0 && cx < Width && cy < Height)
            {
                // Bilinear for photos at native resolution, area filter for tiny block sprites.
                color = Math.Max(sx, sy) <= 2
                    ? Rgb.FromVector(Sample((float)((cx - 0.5) / Math.Max(1, Width - 1)), (float)((cy - 0.5) / Math.Max(1, Height - 1))))
                    : Box(cx, cy, sx, sy);
            }
            var p = (y * width + x) * 3;
            output[p] = color.R;
            output[p + 1] = color.G;
            output[p + 2] = color.B;
        }
        lock (scaled)
        {
            const int budget = 4 * 1024 * 1024;
            if (output.Length > budget) return result;
            if (scaled.TryGetValue(key, out var existing)) return existing;
            if (scaled.Count >= 8 || retainedBytes + output.Length > budget)
            {
                scaled.Clear();
                retainedBytes = 0;
            }
            scaled[key] = result;
            retainedBytes += output.Length;
        }
        return result;
    }

    private Rgb Box(double cx, double cy, double scaleX, double scaleY)
    {
        var left = Math.Max(0, (int)(cx - scaleX * 0.5));
        var right = Math.Min(Width, (int)Math.Ceiling(cx + scaleX * 0.5));
        var top = Math.Max(0, (int)(cy - scaleY * 0.5));
        var bottom = Math.Min(Height, (int)Math.Ceiling(cy + scaleY * 0.5));
        long r = 0, g = 0, b = 0;
        for (var y = top; y < bottom; y++)
        for (var x = left; x < right; x++)
        {
            var i = (y * Width + x) * 3;
            r += data[i]; g += data[i + 1]; b += data[i + 2];
        }
        var n = (right - left) * (bottom - top);
        return new((byte)(r / n), (byte)(g / n), (byte)(b / n));
    }
}
