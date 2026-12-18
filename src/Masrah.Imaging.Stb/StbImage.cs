using StbImageSharp;

namespace Masrah.Imaging.Stb;

public readonly record struct AnimationFrame(RgbImage Image, TimeSpan Delay);

/// <summary>Optional decoding adapter. The engine only needs a decoded RGB24 image.</summary>
public static class StbImage
{
    /// <summary>Stream frames instead of retaining the entire animation. Composites transparency over matte.</summary>
    public static IEnumerable<AnimationFrame> Gif(byte[] data, Rgb matte = default, int maxFrames = 1000)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxFrames);
        using var stream = new MemoryStream(data, writable: false);
        var info = ImageInfo.FromStream(stream);
        if (info is not { Width: > 0, Height: > 0 } size || (long)size.Width * size.Height > 16000000)
            throw new InvalidDataException("Invalid or oversized GIF.");
        stream.Position = 0;
        var bytes = new byte[size.Width * size.Height * 3];
        foreach (var frame in ImageResult.AnimatedGifFramesFromStream(stream, ColorComponents.RedGreenBlueAlpha))
        {
            if (frame.Width != size.Width || frame.Height != size.Height || frame.Data.Length != size.Width * size.Height * 4)
                throw new InvalidDataException("GIF dimensions changed.");
            for (int i = 0, j = 0; i < frame.Data.Length; i += 4, j += 3)
            {
                var a = frame.Data[i + 3];
                bytes[j] = (byte)((a * frame.Data[i] + (255 - a) * matte.R) / 255);
                bytes[j + 1] = (byte)((a * frame.Data[i + 1] + (255 - a) * matte.G) / 255);
                bytes[j + 2] = (byte)((a * frame.Data[i + 2] + (255 - a) * matte.B) / 255);
            }
            yield return new(new RgbImage(size.Width, size.Height, bytes), TimeSpan.FromMilliseconds(Math.Max(10, frame.DelayInMs)));
            if (--maxFrames == 0) yield break;
        }
    }

    public static RgbImage? TryDecode(byte[] data)
    {
        if (data.Length == 0) return null;
        try
        {
            using var stream = new MemoryStream(data, writable: false);
            var info = ImageInfo.FromStream(stream);
            if (info is not { Width: > 0, Height: > 0 } size || (long)size.Width * size.Height > 32_000_000) return null;
            stream.Position = 0;
            var result = ImageResult.FromStream(stream, ColorComponents.RedGreenBlue);
            return new RgbImage(result.Width, result.Height, result.Data);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException or IndexOutOfRangeException
            or NotSupportedException or OverflowException)
        {
            return null;
        }
    }

    public static async Task<RgbImage?> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        try
        {
            var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            return TryDecode(bytes);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}
