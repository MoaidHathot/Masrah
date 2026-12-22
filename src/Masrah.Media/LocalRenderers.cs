using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Masrah.Media;

/// <summary>Only a trusted host can supply an executable and its options. Content is
/// passed through standard input, never through the shell or a command template.</summary>
internal static class LocalRenderer
{
    internal static async Task<byte[]> Run(string executable, IEnumerable<string> args, byte[] content, CancellationToken token, int limit = 32 << 20)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (string argument in args) info.ArgumentList.Add(argument);
        info.Environment["LC_ALL"] = "C";
        ct.ThrowIfCancellationRequested();
        using var process = Process.Start(info) ?? throw new IOException($"Cannot start {executable}.");
        void Kill() { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } }
        using var registration = ct.Register(Kill);
        async Task Send()
        {
            await using var stdin = process.StandardInput.BaseStream;
            await stdin.WriteAsync(content, ct).ConfigureAwait(false);
        }
        async Task<byte[]> Read(Stream input, int bound)
        {
            using var result = new MemoryStream(); byte[] scratch = new byte[32768];
            int n;
            while ((n = await input.ReadAsync(scratch, ct).ConfigureAwait(false)) > 0)
            {
                if (result.Length + n > bound) { Kill(); throw new InvalidDataException("Renderer output too large."); }
                result.Write(scratch, 0, n);
            }
            return result.ToArray();
        }
        try
        {
            var output = Read(process.StandardOutput.BaseStream, limit);
            var errors = Read(process.StandardError.BaseStream, 64 << 10);
            await Task.WhenAll(Send(), output, errors, process.WaitForExitAsync(ct)).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (process.ExitCode != 0) throw new InvalidDataException($"{Path.GetFileName(executable)}: " +
                DisplayText.Truncate(DisplayText.Sanitize(Encoding.UTF8.GetString(errors.Result)), 300));
            return output.Result;
        }
        finally { Kill(); }
    }
}

/// <summary>Local plugins for diagrams and mathematical typesetting. Register explicitly
/// for trusted documents. Built-in CLI adapters never install a renderer or a browser.</summary>
public sealed class DiagramRenderers
{
    private readonly Dictionary<string, Func<string, MediaRequest, CancellationToken, Task<RgbImage>>> renderers = new(StringComparer.OrdinalIgnoreCase);
    public DiagramRenderers Register(string kind, Func<string, MediaRequest, CancellationToken, Task<RgbImage>> render)
    { renderers.Add(kind, render); return this; }
    public DiagramRenderers Command(string kind, string executable, params string[] arguments)
    {
        var decoder = new SkiaDecoder { AllowLocalSvg = true };
        return Register(kind, async (body, request, ct) =>
        {
            var bytes = await LocalRenderer.Run(executable, arguments, Encoding.UTF8.GetBytes(body), ct).ConfigureAwait(false);
            return decoder.Decode(bytes, request, ct);
        });
    }
    public DiagramRenderers D2(string path = "d2") => Command("d2", path, "-", "-");
    public DiagramRenderers Graphviz(string path = "dot") => Command("dot", path, "-Tpng");
    public DiagramRenderers Mermaid(string path = "mmdc") => Command("mermaid", path, "-i", "-", "-o", "-", "-e", "png", "-b", "transparent");
    public Task<RgbImage> RenderAsync(string kind, string source, MediaRequest size, CancellationToken token = default)
    {
        if (source.Length > 1_000_000) throw new ArgumentOutOfRangeException(nameof(source));
        if (!renderers.TryGetValue(kind, out var renderer)) throw new NotSupportedException("No renderer registered for this language.");
        return renderer(source, size, token);
    }
}

/// <summary>Optional Poppler adapter. Pass a trusted local tool directory or use PATH.
/// A page render is independent of text extraction; the document bytes form one revision.</summary>
public sealed class PdfDocument
{
    private readonly byte[] data;
    private readonly string? directory;
    private PdfDocument(byte[] bytes, string? tools) { data = bytes; directory = tools; }
    public int PageCount { get; private set; }
    private string Tool(string name) => directory == null ? name : Path.Combine(directory, name + (OperatingSystem.IsWindows() ? ".exe" : ""));
    public static async Task<PdfDocument> OpenAsync(string path, string? tools = null, CancellationToken token = default)
    {
        var bytes = await new SkiaDecoder { MaxBytes = 128 << 20 }.ReadFileAsync(path, token).ConfigureAwait(false);
        return await OpenBytes(bytes, tools, token).ConfigureAwait(false);
    }
    public static Task<PdfDocument> OpenAsync(ReadOnlyMemory<byte> content, string? tools = null, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (content.IsEmpty || content.Length > 128 << 20) throw new InvalidDataException("Invalid PDF size.");
        return OpenBytes(content.ToArray(), tools, token);
    }
    private static async Task<PdfDocument> OpenBytes(byte[] bytes, string? tools, CancellationToken token)
    {
        var result = new PdfDocument(bytes, tools);
        var info = await LocalRenderer.Run(result.Tool("pdfinfo"), ["-"], bytes, token, 1 << 20).ConfigureAwait(false);
        var pages = Regex.Match(Encoding.UTF8.GetString(info), @"(?m)^Pages:\s+(\d+)").Groups[1].Value;
        if (!int.TryParse(pages, out int count) || count < 1) throw new InvalidDataException("Cannot read PDF page count.");
        result.PageCount = count; return result;
    }
    private string Page(int page) => page >= 1 && page <= PageCount ? page.ToString(System.Globalization.CultureInfo.InvariantCulture) : throw new ArgumentOutOfRangeException(nameof(page));
    public async Task<string> TextAsync(int page, CancellationToken token = default)
    {
        var p = Page(page);
        var bytes = await LocalRenderer.Run(Tool("pdftotext"), ["-f", p, "-l", p, "-enc", "UTF-8", "-", "-"], data, token, 8 << 20).ConfigureAwait(false);
        return DisplayText.Sanitize(Encoding.UTF8.GetString(bytes).ReplaceLineEndings("\n"), true);
    }
    public async Task<RgbImage> RenderAsync(int page, int longestSide, CancellationToken token = default)
    {
        var p = Page(page);
        if (longestSide is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(longestSide));
        var result = await LocalRenderer.Run(Tool("pdftoppm"), ["-f", p, "-l", p, "-singlefile", "-png", "-scale-to", longestSide.ToString(System.Globalization.CultureInfo.InvariantCulture), "-"], data, token).ConfigureAwait(false);
        return new SkiaDecoder().Decode(result, new("page", longestSide, longestSide, Rgb.White), token);
    }
    public async Task<int?> FindAsync(string text, int start = 1, CancellationToken token = default)
    {
        for (int i = start; i <= PageCount; i++)
            if ((await TextAsync(i, token).ConfigureAwait(false)).Contains(text, StringComparison.OrdinalIgnoreCase)) return i;
        return null;
    }
}

public sealed class PdfViewer(string id, PdfDocument document) : Control(id), IDisposable
{
    private readonly ResourceCache<(int, int), RgbImage> pages = new(new(48 << 20));
    private CancellationTokenSource? lifetime;
    private Task<RgbImage>? loading;
    private RgbImage? previous;
    private bool gesture;
    private (int Page, int Size) requested;
    public ImageInspector Inspector { get; } = new();
    public int Page { get; private set; } = 1;
    public override bool CapturesPointer => true;
    public override int Height => 30;
    public void GoTo(int page)
    {
        page = Math.Clamp(page, 1, document.PageCount);
        if (page == Page) return;
        Page = page; Inspector.Reset(); lifetime?.Cancel(); requested = default; previous = null;
    }
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (input is KeyInput { Key: ConsoleKey.PageDown or ConsoleKey.N }) GoTo(Page + 1);
        else if (input is KeyInput { Key: ConsoleKey.PageUp or ConsoleKey.P }) GoTo(Page - 1);
        else
        {
            bool handled = Inspector.Handle(input);
            gesture |= handled && input is MouseInput;
            return handled;
        }
        return true;
    }
    public override void Draw(Frame frame, Rect area)
    {
        if (area.Height < 2 || area.IsEmpty) return;
        Register(frame, area); frame.Input.Describe(Id, "Document", $"Page {Page} of {document.PageCount}");
        if (gesture) { Inspector.Quality.Changed(frame.Elapsed.TotalSeconds); gesture = false; }
        int size = (int)Math.Clamp(Math.Max(area.Width * frame.Geometry.Width, (area.Height - 1) * frame.Geometry.Height) * Math.Max(1, Inspector.Camera.Zoom), 64, 4096);
        if (requested.Page == Page && Inspector.Quality.Preview(frame.Elapsed.TotalSeconds)) size = requested.Size;
        var key = (Page, size);
        if (key != requested)
        {
            lifetime?.Cancel(); lifetime?.Dispose(); requested = key;
            lifetime = CancellationTokenSource.CreateLinkedTokenSource(frame.SceneToken);
            if (pages.TryGet(key, out var cached)) loading = Task.FromResult(cached);
            else
            {
                loading = document.RenderAsync(Page, size, lifetime.Token);
                _ = Notify(loading, frame.Wake, lifetime.Token);
            }
        }
        var content = area with { Height = area.Height - 1 };
        if (loading?.IsCompletedSuccessfully == true)
        {
            var image = loading.Result;
            if (!ReferenceEquals(previous, image) && !pages.TryGet(key, out _)) pages.Put(key, image, image.StorageBytes);
            previous = image;
        }
        if (previous != null) Inspector.Draw(frame, content, previous);
        else frame.Text(content, loading?.IsFaulted == true ? "PDF page unavailable" : "Rendering page…");
        frame.Text(area.Row(area.Height - 1), $"Page {Page}/{document.PageCount}  PgUp/PgDn   +/- zoom  0 fit", frame.Theme.Primary);
    }
    private static async Task Notify(Task<RgbImage> page, Action wake, CancellationToken token)
    {
        try { await page.ConfigureAwait(false); } catch (Exception) { /* shown in the control */ }
        if (!token.IsCancellationRequested) wake();
    }
    public void Dispose() { lifetime?.Cancel(); lifetime?.Dispose(); lifetime = null; pages.Clear(); loading = null; previous = null; Inspector.Reset(); }
}
