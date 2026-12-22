using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;

namespace Masrah;

// A standard 256-color Sixel encoder: adaptive median-cut palette, six-row
// bit planes and run-length encoding. No native image library is required.
public sealed class SixelEncoder
{
    private const int BinCount = 32 * 32 * 32;
    private readonly SixelCache<string> cache = new(Encoding.ASCII.GetString);

    public string Encode(RgbImage image, int width, int height, Rgb matte = default, float cornerRadius = 0,
        ImageFit fit = ImageFit.Cover) => cache.Encode(image, width, height, matte, cornerRadius, fit);

    internal static void Write(Utf8Buffer output, RgbImage image, int width, int height, Rgb matte, float radius,
        ReadOnlySpan<Rgb> palette, bool tiled)
    {
        output.Append("\x1bP0;1;0q\"1;1;"u8).Append(width).Append(';').Append(height);
        for (var i = 0; i < palette.Length; i++)
        {
            var color = palette[i];
            output.Append('#').Append(i).Append(";2;"u8).Append(Percent(color.R)).Append(';')
                .Append(Percent(color.G)).Append(';').Append(Percent(color.B));
        }

        var lookup = ArrayPool<ushort>.Shared.Rent(BinCount);
        var masks = ArrayPool<byte>.Shared.Rent(palette.Length * image.Width);
        try
        {
            lookup.AsSpan(0, BinCount).Clear();
            // A palette entry already in the source bin should win over a
            // neighboring antialias shade closer to the bin's center. Seed
            // backwards so the shared paper (register 0) wins on every tile.
            if (tiled)
                for (int i = palette.Length - 1; i >= 0; i--)
                {
                    var color = palette[i];
                    lookup[BinIndex(color.R, color.G, color.B)] = (ushort)(i + 1);
                }
            WriteBands(output, image, width, height, matte, radius, palette, lookup, masks);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(masks);
            ArrayPool<ushort>.Shared.Return(lookup);
        }
        output.Append("\x1b\\"u8);
    }

    private static int Percent(byte value) => (value * 100 + 127) / 255;

    // Quantize straight into one six-row band. A mask row only needs clearing
    // when a color first appears; its length excludes trailing empty columns.
    private static void WriteBands(Utf8Buffer output, RgbImage image, int targetWidth, int height, Rgb matte, float radius,
        ReadOnlySpan<Rgb> palette, Span<ushort> lookup, Span<byte> masks)
    {
        var width = image.Width;
        // Sixel has no destination rectangle. For FastStretch, keep masks at
        // source width and expand the runs, not an intermediate RGB bitmap.
        // Each edge is the first destination pixel whose center is in this run.
        Span<int> edges = width == targetWidth ? [] : stackalloc int[width + 1];
        for (int i = 0; i < edges.Length; i++) edges[i] = (i * targetWidth + (width - 1) / 2) / width;
        var pixels = image.Pixels;
        Span<int> channels = stackalloc int[palette.Length * 3];
        PrepareChannels(palette, channels);
        Span<int> lengths = stackalloc int[palette.Length];
        for (var row = 0; row < height; row += 6)
        {
            lengths.Clear();
            for (var y = row; y < Math.Min(row + 6, height);)
            {
                // Combine repeated samples into one bit mask, even when a
                // source row straddles bands or the scale isn't an integer.
                int sourceY = y, end = y + 1;
                if (image.Height != height)
                {
                    sourceY = (2 * y + 1) * image.Height / (2 * height);
                    end = Math.Min(row + 6, ((sourceY + 1) * height + (image.Height - 1) / 2) / image.Height);
                }
                var bit = (byte)((1 << (end - row)) - (1 << (y - row)));
                var edge = MathF.Max(0, MathF.Abs(y + 0.5f - height / 2f) - (height / 2f - radius));
                y = end;
                for (var x = 0; x < width; x++)
                {
                    var offset = (sourceY * width + x) * 3;
                    var r = pixels[offset];
                    var g = pixels[offset + 1];
                    var b = pixels[offset + 2];
                    if (radius > 0)
                    {
                        var dx = MathF.Max(0, MathF.Abs(x + 0.5f - width / 2f) - (width / 2f - radius));
                        var coverage = Math.Clamp(radius - MathF.Sqrt(dx * dx + edge * edge) + 0.5f, 0, 1);
                        if (coverage < 1)
                        {
                            r = (byte)(matte.R + (r - matte.R) * coverage);
                            g = (byte)(matte.G + (g - matte.G) * coverage);
                            b = (byte)(matte.B + (b - matte.B) * coverage);
                        }
                    }

                    // Cache only colors actually encountered, including new ones
                    // introduced by the rounded matte. Zero means not yet mapped.
                    ref var entry = ref lookup[BinIndex(r, g, b)];
                    if (entry == 0) entry = (ushort)(Nearest(channels, r, g, b) + 1);
                    var index = entry - 1;
                    var start = index * width;
                    if (lengths[index] == 0) masks.Slice(start, width).Clear();
                    lengths[index] = Math.Max(lengths[index], x + 1);
                    masks[start + x] |= bit;
                }
            }
            var first = true;
            for (var color = 0; color < lengths.Length; color++)
            {
                if (lengths[color] == 0) continue;
                if (!first) output.Append('$');
                first = false;
                output.Append('#').Append(color);
                var line = masks.Slice(color * width, lengths[color]);
                for (var x = 0; x < line.Length;)
                {
                    var symbol = (char)('?' + line[x]);
                    var run = line[x..].IndexOfAnyExcept(line[x]);
                    if (run < 0) run = line.Length - x;
                    int next = x + run;
                    if (!edges.IsEmpty) run = edges[next] - edges[x];
                    if (run >= 4) output.Append('!').Append(run).Append(symbol);
                    else for (var n = 0; n < run; n++) output.Append(symbol);
                    x = next;
                }
            }
            if (row + 6 < height) output.Append('-');
        }
    }

    private static int BinIndex(int r, int g, int b) => (r >> 3) * 1024 + (g >> 3) * 32 + (b >> 3);

    // A planar palette lets one SIMD instruction compare several colors.
    private static void PrepareChannels(ReadOnlySpan<Rgb> palette, Span<int> channels)
    {
        for (var i = 0; i < palette.Length; i++)
        {
            channels[i] = palette[i].R;
            channels[i + palette.Length] = palette[i].G;
            channels[i + 2 * palette.Length] = palette[i].B;
        }
    }

    // Measure how well the existing colors still represent this tile. Sample
    // the same positions each time. A golden-ratio step through the flattened
    // image avoids fixed strides that alias horizontal bands.
    internal static double ColorError(ReadOnlySpan<byte> pixels, ReadOnlySpan<Rgb> palette)
    {
        Span<int> channels = stackalloc int[palette.Length * 3];
        PrepareChannels(palette, channels);
        int count = pixels.Length / 3, samples = Math.Min(count, 1024);
        long error = 0;
        for (int i = 0; i < samples; i++)
        {
            int pixel = samples == count ? i : (int)((unchecked((uint)i * 2654435769u) * (ulong)count) >> 32);
            int offset = pixel * 3;
            int r = pixels[offset], g = pixels[offset + 1], b = pixels[offset + 2];
            var color = palette[Nearest(channels, r, g, b)];
            int dr = color.R - r, dg = color.G - g, db = color.B - b;
            error += dr * dr + dg * dg + db * db;
        }
        return (double)error / samples;
    }

    private static int Nearest(ReadOnlySpan<int> channels, int r, int g, int b)
    {
        // Match the center of the 5-bit bin, not the first pixel in the bin.
        r = (r & 248) + 4;
        g = (g & 248) + 4;
        b = (b & 248) + 4;
        // Pack the index below the squared distance to keep the first color
        // on ties, including across vector lanes and the scalar tail.
        var count = channels.Length / 3;
        var best = int.MaxValue;
        var i = 0;
        if (Vector.IsHardwareAccelerated && count >= Vector<int>.Count)
        {
            var minima = new Vector<int>(int.MaxValue);
            for (; i <= count - Vector<int>.Count; i += Vector<int>.Count)
            {
                var dr = new Vector<int>(channels[i..]) - new Vector<int>(r);
                var dg = new Vector<int>(channels[(i + count)..]) - new Vector<int>(g);
                var db = new Vector<int>(channels[(i + 2 * count)..]) - new Vector<int>(b);
                var score = ((dr * dr + dg * dg + db * db) << 8) + Vector<int>.Indices + new Vector<int>(i);
                minima = Vector.Min(minima, score);
            }
            for (var lane = 0; lane < Vector<int>.Count; lane++) best = Math.Min(best, minima[lane]);
        }
        for (; i < count; i++)
        {
            var dr = channels[i] - r;
            var dg = channels[i + count] - g;
            var db = channels[i + 2 * count] - b;
            best = Math.Min(best, ((dr * dr + dg * dg + db * db) << 8) + i);
        }
        return best & 255;
    }

    // 2048 * 2048 * 255 fits in an int, even for a single solid-color bin.
    private struct Bin { public int R, G, B, Count; }
    private readonly record struct Box(int Start, int Length, int Count, int Axis, long Score);

    private static Box Measure(ReadOnlySpan<Bin> bins, int start, int length)
    {
        int minR = 255, minG = 255, minB = 255, maxR = 0, maxG = 0, maxB = 0, count = 0;
        foreach (var bin in bins.Slice(start, length))
        {
            minR = Math.Min(minR, bin.R); maxR = Math.Max(maxR, bin.R);
            minG = Math.Min(minG, bin.G); maxG = Math.Max(maxG, bin.G);
            minB = Math.Min(minB, bin.B); maxB = Math.Max(maxB, bin.B);
            count += bin.Count;
        }
        var range = Math.Max(maxR - minR, Math.Max(maxG - minG, maxB - minB));
        var axis = range == maxR - minR ? 0 : range == maxG - minG ? 1 : 2;
        return new(start, length, count, axis, (long)count * range * range);
    }

    internal static int BuildPalette(ReadOnlySpan<byte> pixels, Rgb matte, Span<Rgb> palette)
    {
        var rented = ArrayPool<Bin>.Shared.Rent(BinCount);
        try
        {
            var bins = rented.AsSpan(0, BinCount);
            bins.Clear();
            for (var i = 0; i < pixels.Length; i += 3)
            {
                var r = pixels[i];
                var g = pixels[i + 1];
                var b = pixels[i + 2];
                ref var bin = ref bins[BinIndex(r, g, b)];
                bin.Count++;
                bin.R += r;
                bin.G += g;
                bin.B += b;
            }
            // Compact in bin order, reusing the histogram for all box splits.
            var used = 0;
            foreach (var bin in bins)
            {
                if (bin.Count == 0) continue;
                bins[used++] = new Bin { Count = bin.Count, R = bin.R / bin.Count, G = bin.G / bin.Count, B = bin.B / bin.Count };
            }
            palette[0] = matte;
            return SplitPalette(bins[..used], palette[1..]) + 1;
        }
        finally { ArrayPool<Bin>.Shared.Return(rented); }
    }

    private static int SplitPalette(Span<Bin> bins, Span<Rgb> colors)
    {
        Span<Box> boxes = stackalloc Box[255];
        boxes[0] = Measure(bins, 0, bins.Length);
        var count = 1;
        while (count < colors.Length)
        {
            var best = 0;
            for (var i = 1; i < count; i++)
                if (boxes[i].Score > boxes[best].Score) best = i;
            var box = boxes[best];
            if (box.Score == 0) break;
            var range = bins.Slice(box.Start, box.Length);
            switch (box.Axis)
            {
                case 0: range.Sort(static (a, b) => a.R.CompareTo(b.R)); break;
                case 1: range.Sort(static (a, b) => a.G.CompareTo(b.G)); break;
                default: range.Sort(static (a, b) => a.B.CompareTo(b.B)); break;
            }
            var sum = 0;
            var split = 0;
            while (split < range.Length - 1 && sum < box.Count / 2) sum += range[split++].Count;
            // Preserve first-wins ties and palette order: remove, then append both children.
            boxes[(best + 1)..count].CopyTo(boxes[best..]);
            boxes[count - 1] = Measure(bins, box.Start, split);
            boxes[count++] = Measure(bins, box.Start + split, range.Length - split);
        }
        for (var i = 0; i < count; i++)
        {
            var box = boxes[i];
            int r = 0, g = 0, b = 0;
            foreach (var bin in bins.Slice(box.Start, box.Length))
            {
                r += bin.R * bin.Count;
                g += bin.G * bin.Count;
                b += bin.B * bin.Count;
            }
            colors[i] = new Rgb((byte)(r / box.Count), (byte)(g / box.Count), (byte)(b / box.Count));
        }
        return count;
    }
}

// Sixel is ASCII. Live writers retain the wire bytes directly; the public
// string API retains just the string. Neither cache ever owns a pooled array.
internal sealed class SixelCache<T>(Func<ReadOnlySpan<byte>, T> store)
{
    private readonly record struct Key(long Image, long Palette, int Width, int Height, Rgb Matte, float Radius, ImageFit Fit);
    private readonly Rgb[] colors = new Rgb[256];
    private (long Source, int Limit, Rgb Matte, bool Animated) paletteKey;
    private int paletteLength;
    private readonly ConditionalWeakTable<object, PaletteHistory> histories = new();

    // Rebuilding a median-cut palette for every exposure makes distant motion
    // change the color of a perfectly still sky. Keep the palette while its
    // error stays near the original fit. Compare against the anchor, not the
    // preceding frame, so a gradual change of lighting also gets a fresh fit.
    private sealed class PaletteHistory
    {
        private Rgb[]? anchor;
        private double errorLimit;

        public int Select(ReadOnlySpan<byte> pixels, Rgb matte, Span<Rgb> colors)
        {
            if (anchor != null && anchor.Length == colors.Length && anchor[0] == matte &&
                SixelEncoder.ColorError(pixels, anchor) <= errorLimit)
            {
                anchor.CopyTo(colors);
                return colors.Length;
            }

            int length = SixelEncoder.BuildPalette(pixels, matte, colors);
            // Sparse images need no lossy palette reduction. Let small new
            // accents take their own slots immediately, even on a solid field.
            if (length < colors.Length) anchor = null;
            else
            {
                if (anchor?.Length != length) anchor = new Rgb[length];
                colors.CopyTo(anchor);
                // Allow a 75% increase over the initial quantization noise
                // plus about six RGB levels per channel for minor motion.
                errorLimit = SixelEncoder.ColorError(pixels, colors) * 1.75 + 100;
            }
            return length;
        }
    }
    private readonly Dictionary<Key, T> cache = new();
    private readonly Queue<(Key Key, int Length)> order = new();
    private int retained;
    public int Count => cache.Count;
    public int Retained => retained;

    public T Encode(RgbImage image, int width, int height, Rgb matte, float radius, ImageFit fit,
        RgbImage? source = null, object? series = null)
    {
        width = Math.Clamp(width, 1, ImageGeometry.SixelLimit);
        height = Math.Clamp(height, 1, ImageGeometry.SixelLimit);
        radius = Math.Clamp(radius, 0, Math.Min(width, height) * 0.5f);
        if (source is { Width: > ImageGeometry.SixelLimit } or { Height: > ImageGeometry.SixelLimit }) source = null;
        var key = new Key(image.Id, source?.Id ?? (series == null ? 0 : image.Id), width, height, matte, radius, fit);
        if (cache.TryGetValue(key, out var saved)) return saved;
        using var output = new Utf8Buffer(Math.Clamp(width * height / 2, 256, 65536), pooled: true);
        if (fit != ImageFit.FastStretch || radius > 0 || image.Width > width || image.Height > height)
            image = image.Resize(width, height, fit, matte);
        // Only FastStretch leaves a smaller source. Reuse the parent palette
        // across consecutive fragments without retaining the parent bitmap.
        int colorCount = image.Width * 4 <= width ? 64 : image.Width * 2 <= width ? 128 : 256;
        source ??= image;
        var selection = (source.Id, colorCount, matte, series != null);
        if (paletteKey != selection)
        {
            var destination = colors.AsSpan(0, colorCount);
            paletteLength = series == null ? SixelEncoder.BuildPalette(source.Pixels, matte, destination)
                : histories.GetValue(series, static _ => new()).Select(source.Pixels, matte, destination);
            paletteKey = selection;
        }
        SixelEncoder.Write(output, image, width, height, matte, radius, colors.AsSpan(0, paletteLength), series != null);
        var encoded = store(output.Written);
        const int limit = 8 * 1024 * 1024;
        if (output.Length > limit) return encoded;
        while (order.Count >= 32 || retained + output.Length > limit)
        {
            var evicted = order.Dequeue();
            cache.Remove(evicted.Key);
            retained -= evicted.Length;
        }
        cache.Add(key, encoded);
        order.Enqueue((key, output.Length));
        retained += output.Length;
        return encoded;
    }
}
