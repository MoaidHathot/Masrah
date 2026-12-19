using System.Net;
using System.Text;
using System.Text.Json;

namespace Masrah.Export;

public static class FrameExport
{
    public static RgbImage Raster(this PixelSurface surface)
    {
        var bytes = new byte[checked(surface.Pixels.Length * 3)];
        for (var i = 0; i < surface.Pixels.Length; i++)
        {
            var rgb = Rgb.FromVector(surface.Pixels[i]);
            (bytes[3 * i], bytes[3 * i + 1], bytes[3 * i + 2]) = (rgb.R, rgb.G, rgb.B);
        }
        return new(surface.Width, surface.Height, bytes);
    }
    /// <summary>Portable pixel-font approximation of a terminal. Use SVG if full text fidelity is important.</summary>
    public static RgbImage Raster(this Canvas canvas)
    {
        const string blocks = " ▘▝▀▖▌▞▛▗▚▐▜▄▙▟█";
        var width = checked(canvas.Width * 6);
        var height = checked(canvas.Height * 12);
        var bytes = new byte[checked(width * height * 3)];
        for (var row = 0; row < canvas.Height; row++)
            for (var col = 0; col < canvas.Width; col++)
            {
                var cell = canvas[col, row];
                var mask = blocks.IndexOf(cell.Glyph);
                var sixths = cell.Cluster == null ? -1 : Sextants.Mask(cell.Cluster);
                for (var j = 0; j < 12; j++)
                    for (var i = 0; i < 6; i++)
                    {
                        var lit = sixths >= 0 ? (sixths & (1 << (j / 4 * 2 + i / 3))) != 0 :
                            mask >= 0 ? (mask & (1 << (j / 6 * 2 + i / 3))) != 0 : PixelFont.IsSet(cell.Glyph, i, j - 2);
                        var rgb = lit ? cell.Foreground : cell.Background;
                        var p = ((row * 12 + j) * width + col * 6 + i) * 3;
                        (bytes[p], bytes[p + 1], bytes[p + 2]) = (rgb.R, rgb.G, rgb.B);
                    }
            }
        foreach (var item in canvas.Images)
        {
            var image = item.Image.Resize(item.Columns * 6, item.Rows * 12, item.Fit, item.Matte);
            for (var y = 0; y < image.Height; y++) image.Pixels.Slice(y * image.Width * 3, image.Width * 3)
                .CopyTo(bytes.AsSpan(((item.Y * 12 + y) * width + item.X * 6) * 3));
        }
        return new(width, height, bytes);
    }
    private static string Hex(Rgb rgb) => $"#{rgb.R:X2}{rgb.G:X2}{rgb.B:X2}";
    public static string Svg(this Canvas canvas)
    {
        var text = new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 {canvas.Width * 9} {canvas.Height * 18}' font-family='monospace' font-size='15' xml:space='preserve'>");
        for (var y = 0; y < canvas.Height; y++)
        {
            for (var x = 0; x < canvas.Width;)
            {
                var start = x;
                var bg = canvas[x++, y].Background;
                while (x < canvas.Width && canvas[x, y].Background == bg) x++;
                text.Append($"<rect x='{start * 9}' y='{y * 18}' width='{(x - start) * 9}' height='18' fill='{Hex(bg)}'/>");
            }
            for (var x = 0; x < canvas.Width;)
            {
                var start = x;
                var fg = canvas[x, y].Foreground;
                var run = new StringBuilder();
                while (x < canvas.Width && (canvas[x, y].Foreground == fg || canvas[x, y].IsContinuation))
                {
                    var cell = canvas[x++, y];
                    if (!cell.IsContinuation) run.Append(cell.Cluster ?? cell.Glyph.ToString());
                }
                var value = DisplayText.Sanitize(run.ToString());
                if (string.IsNullOrWhiteSpace(value)) continue;
                text.Append($"<text x='{start * 9}' y='{y * 18 + 14}' textLength='{(x - start) * 9}' lengthAdjust='spacingAndGlyphs' fill='{Hex(fg)}'>{WebUtility.HtmlEncode(value)}</text>");
            }
        }
        foreach (var item in canvas.Images)
        {
            using var png = new MemoryStream();
            Png.Write(png, item.Image.Resize(item.Columns * 9, item.Rows * 18, item.Fit, item.Matte));
            text.Append($"<image x='{item.X * 9}' y='{item.Y * 18}' width='{item.Columns * 9}' height='{item.Rows * 18}' href='data:image/png;base64,{Convert.ToBase64String(png.ToArray())}'/>");
        }
        return text.Append("</svg>").ToString();
    }

    /// <summary>Output-only asciicast v2. Emit a resize before the first frame of a new size.</summary>
    public static void Asciicast(TextWriter output, IEnumerable<(TimeSpan At, Canvas Frame)> frames)
    {
        var writer = new AnsiWriter();
        var last = TimeSpan.Zero;
        int w = 0, h = 0;
        foreach (var (at, frame) in frames)
        {
            if (at < last) throw new ArgumentException("Frame times must be monotonic.");
            last = at;
            if (w == 0) output.WriteLine(JsonSerializer.Serialize(new { version = 2, width = frame.Width, height = frame.Height }));
            else if (w != frame.Width || h != frame.Height) output.WriteLine(JsonSerializer.Serialize(new object[] { at.TotalSeconds, "r", $"{frame.Width}x{frame.Height}" }));
            (w, h) = (frame.Width, frame.Height);
            var delta = writer.Render(frame);
            if (delta.Length > 0) output.WriteLine(JsonSerializer.Serialize(new object[] { at.TotalSeconds, "o", delta }));
        }
    }

    public static void Html(TextWriter output, IEnumerable<Canvas> frames, int fps = 12)
    {
        if (fps is < 1 or > 240) throw new ArgumentOutOfRangeException(nameof(fps));
        output.Write("<!doctype html><meta charset=utf-8><title>Masrah</title><style>body{background:#070b14}svg{max-height:88vh}</style><main></main><button>Play / pause</button><input type=range min=0 value=0><script>const frames=[");
        foreach (var frame in frames) { output.Write(JsonSerializer.Serialize(frame.Svg())); output.Write(','); }
        output.Write("];");
        output.Write("let i=0,playing=!matchMedia('(prefers-reduced-motion:reduce)').matches;const slider=document.querySelector('input');slider.max=Math.max(0,frames.length-1);function show(){document.querySelector('main').innerHTML=frames[i]||'';slider.value=i}slider.oninput=()=>{playing=false;i=+slider.value;show()};document.querySelector('button').onclick=()=>playing=!playing;show();setInterval(()=>{if(playing&&frames.length){i=(i+1)%frames.length;show()}},1000/");
        output.Write(fps);
        output.Write(");</script>");
    }
}
