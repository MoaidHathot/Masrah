using StbImageSharp;

namespace Masrah.Imaging.Stb;

/// <summary>Optional decoding adapter. The engine only needs a decoded RGB24 image.</summary>
public static class StbImage
{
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
