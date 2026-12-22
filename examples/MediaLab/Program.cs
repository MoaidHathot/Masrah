using Masrah;
using Masrah.Media;

// The viewer explicitly opens one local file. Only --diagram launches a diagram renderer.
var stage = Stage.Create().WithDisplay(new(NoMouse: false) { CoalescePointer = true, ProbeTextSizing = true }).EnableDiagnostics();
if (args is ["--help"])
{
    Console.WriteLine("MediaLab [picture | document.pdf | --text document.pdf | --diagram d2|dot|mermaid file]");
    return 0;
}
try
{
    if (args is ["--text", var file])
    {
        var pdf = await PdfDocument.OpenAsync(file, Environment.GetEnvironmentVariable("MASRAH_POPPLER"));
        for (int i = 1; i <= pdf.PageCount; i++) Console.WriteLine(await pdf.TextAsync(i));
        return 0;
    }
    if (args is [var book] && Path.GetExtension(book).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
    {
        var pdf = await PdfDocument.OpenAsync(book, Environment.GetEnvironmentVariable("MASRAH_POPPLER"));
        if (Console.IsOutputRedirected) { Console.WriteLine(await pdf.TextAsync(1)); return 0; }
        using var viewer = new PdfViewer("pdf", pdf);
        return await stage.Draw(f =>
        {
            if (f.Input.Pressed(ConsoleKey.Q)) f.Quit();
            f.Widget(viewer, f.Bounds);
        }).RunAsync();
    }
    var decoder = new SkiaDecoder { AllowLocalSvg = true };
    var view = new ImageInspector();
    RgbImage? picture = null;
    AnimationPlayer? movie = null;
    if (args is ["--diagram", var kind, var path])
    {
        var source = await File.ReadAllTextAsync(path);
        picture = await new DiagramRenderers().D2().Graphviz().Mermaid().RenderAsync(kind, source, new(kind, 2048, 2048, Rgb.White));
    }
    else if (args is [var filename])
    {
        var bytes = await decoder.ReadFileAsync(filename);
        var info = decoder.Probe(bytes);
        int side = Math.Min(4096, Math.Max(info.Width, info.Height));
        var request = new MediaRequest(filename, side, side, stage.Theme.Background);
        if (info.Frames > 1) movie = new(() => decoder.Frames(bytes, request));
        else picture = decoder.Decode(bytes, request);
    }
    else if (args.Length != 0) throw new ArgumentException("See --help for valid arguments.");
    using var player = movie;
    using var type = new Typography();
    var formula = Equation.Row(Equation.Symbol("f").Subscript(Equation.Symbol("n")), Equation.Symbol("(x) = "),
        Equation.Fraction(Equation.Root(Equation.Symbol("π")), Equation.Symbol("2").Power(Equation.Symbol("n"))));
    var math = picture == null && player == null ? formula.Rasterize(900, 280, Rgb.White, stage.Theme.Background) : null;
    bool plain = false;
    return await stage.Draw(f =>
    {
        var full = f.Bounds;
        if (full.Width < 24 || full.Height < 8) { f.Text(full, "Resize to 24 x 8"); return; }
        var area = full.Row(1, full.Height - 3);
        foreach (var input in f.Input.Events)
        {
            if (input is KeyInput { Key: ConsoleKey.Q }) f.Quit();
            else if (input is KeyInput { Key: ConsoleKey.T }) plain = !plain;
            else if (input is KeyInput { Key: ConsoleKey.P } && player != null) player.Paused = !player.Paused;
            else if (picture != null) view.Handle(input);
        }
        if (picture != null) view.Draw(f, area, picture);
        else if (player != null) player.Draw(f, area);
        else
        {
            int w = Math.Min(65, area.Width - 4);
            var column = new Rect((area.Width - w) / 2, area.Y, w, area.Height);
            type.Draw(f, "title", column.Row(1, 3), "Masrah · مسرح", selectText: plain);
            type.Draw(f, "sample", column.Row(5, 3), "Typography   /   טקסט   /   123", new(Pixels: 32, Bold: true), plain, f.Theme.Primary);
            var slot = column.Row(10, 8);
            if (!slot.IsEmpty)
            {
                if (plain || f.Snapshot || f.Canvas.Ascii) f.Text(slot, formula.PlainText);
                else f.Image(slot, math!);
            }
            type.Draw(f, "rotate", column.Row(20, 5), "Rotated label", new(Pixels: 24, Angle: -13), plain, f.Theme.Accent);
        }
        f.Text(full, "  MEDIA LAB", f.Theme.Primary, CellStyle.Bold);
        string keys = picture != null ? $"{view.Camera.Zoom * 100:F0}%    wheel zoom   drag pan   0 fit   1 original" :
            player != null ? "P pause / resume" : "T typography / text";
        f.Text(full.Row(full.Height - 1), $"  {keys}   F12 inspect   Q quit", f.Theme.Muted);
    }).RunAsync();
}
catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or NotSupportedException or System.ComponentModel.Win32Exception)
{
    Console.Error.WriteLine(DisplayText.Sanitize(error.Message)); return 1;
}
