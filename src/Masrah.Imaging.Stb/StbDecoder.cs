using StbImageSharp;

namespace Masrah.Imaging.Stb;

/// <summary>Portable provider for the engine's visible-first work queue.</summary>
public sealed class StbDecoder : IMediaDecoder
{
    public MediaInfo Probe(byte[] bytes)
    {
        using var input = new MemoryStream(bytes, false);
        return Probe(input);
    }
    public MediaInfo Probe(Stream stream)
    {
        var info = ImageInfo.FromStream(stream);
        if (info is not { Width: > 0, Height: > 0 } size || (long)size.Width * size.Height > 32_000_000)
            throw new InvalidDataException("Unsupported or oversized image.");
        return new(size.Width, size.Height);
    }
    public RgbImage Decode(byte[] bytes, MediaRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var size = Probe(bytes);
        using var input = new MemoryStream(bytes, false);
        var raw = ImageResult.FromStream(input, ColorComponents.RedGreenBlueAlpha);
        cancellationToken.ThrowIfCancellationRequested();
        var image = RgbImage.FromRgba(size.Width, size.Height, raw.Data, request.Paper);
        var scale = Math.Min(Math.Min(request.Width, ImageGeometry.RasterLimit) / (double)image.Width,
            Math.Min(request.Height, ImageGeometry.RasterLimit) / (double)image.Height);
        return scale >= 1 ? image : image.Resize(Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)), ImageFit.Stretch);
    }
}
