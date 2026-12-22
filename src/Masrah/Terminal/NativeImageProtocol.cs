namespace Masrah;

public enum ImageProtocol { Sixel, Kitty, ITerm2 }

/// <summary>Transports allowed during automatic negotiation. Explicit image choices take precedence.</summary>
[Flags]
public enum ImageProtocols { None = 0, Sixel = 1, Kitty = 2, ITerm2 = 4, All = Sixel | Kitty | ITerm2 }

public static class NativeImageProtocol
{
    /// <summary>Sixel is still negotiated via terminal replies. Avoid sending APC or OSC through unknown multiplexers.</summary>
    public static ImageProtocol Select(DisplayOptions options, Func<string, string?> environment)
    {
        if (options.Image == "kitty") return ImageProtocol.Kitty;
        if (options.Image == "iterm") return ImageProtocol.ITerm2;
        if (options.Image != "auto" || !string.IsNullOrEmpty(environment("TMUX")) || !string.IsNullOrEmpty(environment("STY"))) return ImageProtocol.Sixel;
        if ((options.AutomaticImages & ImageProtocols.Kitty) != 0 && environment("TERM") == "xterm-kitty" && !string.IsNullOrEmpty(environment("KITTY_WINDOW_ID"))) return ImageProtocol.Kitty;
        if ((options.AutomaticImages & ImageProtocols.ITerm2) != 0 && environment("TERM_PROGRAM") == "iTerm.app") return ImageProtocol.ITerm2;
        return ImageProtocol.Sixel;
    }

    internal static bool ProbeKitty(DisplayOptions options, Func<string, string?> environment) =>
        options.Image == "auto" && (options.AutomaticImages & ImageProtocols.Kitty) != 0 &&
        string.IsNullOrEmpty(environment("TMUX")) && string.IsNullOrEmpty(environment("STY"));

    /// <summary>The actual transport for a frame, or null for cells. Unlike Select, this also checks reports and geometry.</summary>
    public static ImageProtocol? Resolve(DisplayOptions options, TerminalCapabilities capabilities,
        TerminalReports reports, Func<string, string?> environment)
    {
        if (!capabilities.Interactive || capabilities.Colors == ColorMode.None || capabilities.Ascii ||
            options.Ascii || options.Plain || options.Image == "blocks") return null;
        var protocol = Select(options, environment);
        if (reports.KittyGraphics is bool supported && ProbeKitty(options, environment))
        {
            if (supported) return ImageProtocol.Kitty;
            if (protocol == ImageProtocol.Kitty) protocol = ImageProtocol.Sixel;
        }
        if (protocol == ImageProtocol.Sixel && !reports.UseSixel(options, capabilities.Ascii)) return null;
        return protocol;
    }

    internal static void Write(Utf8Buffer output, ImagePlacement placement, CellPixels cell, ImageProtocol protocol, int id, bool move = false)
    {
        var w = Math.Min(ImageGeometry.RasterLimit, placement.Columns * cell.Width);
        var h = Math.Min(ImageGeometry.RasterLimit, placement.Rows * cell.Height);
        var radius = Math.Min(Math.Min(w, h) * .5f, Math.Min(cell.Width, cell.Height) * placement.CornerRadius);
        // Both transports take the destination in cells, separately from the
        // source pixels. Avoid expanding animated artwork just to transmit it.
        var image = placement.Image;
        if (placement.Fit != ImageFit.FastStretch || radius > 0 || image.Width > w || image.Height > h)
            image = image.Resize(w, h, placement.Fit, placement.Matte);
        if (radius > 0)
        {
            var rgb = image.Pixels.ToArray();
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    var dx = Math.Max(0, MathF.Abs(x + .5f - w / 2f) - w / 2f + radius);
                    var dy = Math.Max(0, MathF.Abs(y + .5f - h / 2f) - h / 2f + radius);
                    if (dx == 0 || dy == 0) continue;
                    var color = Rgb.Lerp(placement.Matte, image.GetPixel(x, y), radius - MathF.Sqrt(dx * dx + dy * dy) + .5f);
                    var p = (y * w + x) * 3;
                    (rgb[p], rgb[p + 1], rgb[p + 2]) = (color.R, color.G, color.B);
                }
            image = new(w, h, rgb);
        }
        output.Append("\u001b7\x1b[").Append(placement.Y + 1).Append(';').Append(placement.X + 1).Append('H');
        if (protocol == ImageProtocol.Kitty)
        {
            image = placement.WindowSource ?? image;
            var alpha = !image.Rgba.IsEmpty;
            if (move) output.Append("\x1b_Ga=p");
            else output.Append("\x1b_Ga=T,f=").Append(alpha ? 32 : 24);
            output.Append(",q=2,C=1,i=").Append(id).Append(",p=1");
            if (!move) output.Append(",s=").Append(image.Width).Append(",v=").Append(image.Height);
            output.Append(",c=").Append(placement.Columns).Append(",r=").Append(placement.Rows);
            if (placement.WindowSource != null)
            {
                var rect = placement.SourcePixels;
                output.Append(",x=").Append(rect.X).Append(",y=").Append(rect.Y).Append(",w=").Append(rect.Width).Append(",h=").Append(rect.Height);
            }
            if (move) { output.Append(";\x1b\\\u001b8"); return; }
            output.Append(',');
            var pixels = alpha ? image.Rgba : image.Pixels;
            while (!pixels.IsEmpty)
            {
                // 3072 raw bytes encode to exactly one 4096-character APC payload.
                var length = Math.Min(3072, pixels.Length);
                output.Append(length == pixels.Length ? "m=0;" : "m=1;").AppendBase64(pixels[..length]).Append("\x1b\\");
                pixels = pixels[length..];
                if (!pixels.IsEmpty) output.Append("\x1b_Gq=2,");
            }
        }
        else
        {
            using var data = new MemoryStream();
            Png.Write(data, image);
            output.Append("\x1b]1337;File=inline=1;preserveAspectRatio=0;width=").Append(placement.Columns).Append(";height=").Append(placement.Rows)
                .Append(':').AppendBase64(data.GetBuffer().AsSpan(0, (int)data.Length)).Append('\a');
        }
        output.Append("\u001b8");
    }
}
