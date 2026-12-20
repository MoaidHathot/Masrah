using Masrah.Examples;
using Masrah.Export;

namespace Masrah.Playground;

internal static class Exporter
{
    public static void Write(Stage stage, Options cli)
    {
        var path = cli.Output!;
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (cli.Demo == "studio" && extension is ".json" or ".cs")
        {
            stage.RenderAt(cli.Width, cli.Height, TimeSpan.Zero, snapshot: true);
            var clip = ((MasrahStudio)stage.CurrentScene!).Clip;
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            using var code = new StreamWriter(stream);
            code.Write(extension == ".json" ? clip.Save() : clip.GenerateCSharp());
            return;
        }
        if (extension is not (".gif" or ".png" or ".svg" or ".html" or ".cast" or ".ansi"))
            throw new ArgumentException("Choose .gif .png .svg .html .cast or .ansi");
        if (cli.Frames > 1 && extension is ".png" or ".svg" or ".ansi") throw new ArgumentException("Use GIF, HTML or cast for multiple frames.");
        // Match FrameExport's actual output grid. Do not collapse native artwork to
        // quadrant characters and enlarge those characters for an image export.
        bool artwork = cli.Detail == SoundingsDetail.Native && extension is ".png" or ".svg" or ".gif"
            && !cli.Display.Ascii && !cli.Display.Plain && cli.Display.Image != "blocks";
        if (artwork) stage.WithDisplay(cli.Display with { CellSize = extension == ".svg" ? new(9, 18) : new(6, 12) });
        IEnumerable<(TimeSpan At, Canvas Frame)> Frames()
        {
            for (var i = 0; i < cli.Frames; i++)
            {
                var time = TimeSpan.FromSeconds((double)i / cli.Display.Fps);
                yield return (time, stage.RenderAt(cli.Width, cli.Height, TimeSpan.FromSeconds(cli.Time) + time,
                    nativeImages: artwork, snapshot: !artwork && cli.Frames == 1));
            }
        }
        using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        switch (extension)
        {
            case ".gif":
                using (var writer = new GifWriter(target, cli.Width * 6, cli.Height * 12))
                    foreach (var (_, frame) in Frames()) writer.Write(frame.Raster(), TimeSpan.FromSeconds(1d / cli.Display.Fps));
                return;
            case ".png": Png.Write(target, Frames().First().Frame.Raster()); return;
        }
        using var output = new StreamWriter(target);
        switch (extension)
        {
            case ".html": FrameExport.Html(output, Frames().Select(x => x.Frame), cli.Display.Fps); break;
            case ".cast": FrameExport.Asciicast(output, Frames()); break;
            case ".svg": output.Write(Frames().First().Frame.Svg()); break;
            case ".ansi": output.Write(Frames().First().Frame.ToAnsi()); break;
        }
    }
}
