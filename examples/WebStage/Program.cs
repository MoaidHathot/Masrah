using Masrah;
using Masrah.Examples;
using Masrah.Hosting;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
var app = builder.Build();
var runtime = (IJSInProcessRuntime)app.Services.GetRequiredService<IJSRuntime>();
using var stage = DotNetObjectReference.Create(new WebStage(runtime));
runtime.InvokeVoid("connectStage", stage);
await app.RunAsync();

public sealed class WebStage(IJSInProcessRuntime runtime)
{
    private const int Width = 120, Height = 40;
    private BrowserDriver? driver;
    private readonly Cell[] previous = new Cell[Width * Height];
    private readonly byte[] cells = new byte[Width * Height * 10];
    private Stage scene = null!;
    private Soundings? bay;
    private Soundings.GuidePrint? lastPrint;
    private readonly Dictionary<int, byte[]> illustrations = [];
    private PrismRelay? game;
    private bool wasVector, repaint;
    private double epoch = -1;

    [JSInvokable]
    public void Switch(bool puzzle, bool reduced)
    {
        driver?.Stop();
        game = puzzle ? new PrismRelay() : null;
        bay = puzzle ? null : new Soundings(serial: true);
        scene = game?.Create() ?? bay!.Create();
        scene.WithDisplay(new(NoMotion: reduced));
        driver=new BrowserDriver(Paint);
        _ = scene.WithDriver(driver).RunAsync();
        repaint = true;
        epoch = -1;
    }

    [JSInvokable]
    public void Refresh(string quality, int artWidth, int artHeight)
    {
        bay?.ConfigureDisplay(quality, artWidth, artHeight);
        repaint = true;
        scene.Invalidate();
    }

    [JSInvokable]
    public void Key(string code, string text, bool shift)
    {
        var name = code.Replace("ArrowLeft", "LeftArrow").Replace("ArrowRight", "RightArrow")
            .Replace("ArrowDown", "DownArrow").Replace("ArrowUp", "UpArrow");
        if (name.StartsWith("Key")) name = name[3..];
        if (name.StartsWith("Digit")) name = "D" + name[5..];
        if (name == "Space") name = "Spacebar";
        if (Enum.TryParse<ConsoleKey>(name, out var key)) driver?.Send(new KeyInput(key, text.Length == 1 ? text[0] : '\0', shift ? ConsoleModifiers.Shift : 0));
    }
    [JSInvokable]
    public void Press(int x, int y)
    {
        driver?.Send(new MouseInput(MouseKind.Press, 0, x, y));
        driver?.Send(new MouseInput(MouseKind.Release, 0, x, y));
    }
    [JSInvokable]
    public void Tick(double timestamp)
    {
        if (epoch < 0) epoch = timestamp;
        driver?.Tick(TimeSpan.FromMilliseconds(timestamp - epoch),Width,game != null ? Height : 36);
    }
    private void Paint(Canvas frame)
    {
        var vectors = bay?.Vectors;
        if ((vectors != null) != wasVector) repaint = true;
        wasVector = vectors != null;
        if (bay?.Print != lastPrint || repaint && lastPrint != null)
        {
            lastPrint = bay?.Print;
            if (lastPrint is { } print)
            {
                if (!illustrations.TryGetValue(print.Subject, out var packet))
                    illustrations[print.Subject] = packet = bay!.PrintPacket(print.Subject);
                var slot = print.Slot;
                runtime.InvokeVoid("paintGuide", packet, print.Title, print.Width, print.Height,
                    slot.X, slot.Y, slot.Width, slot.Height, frame.Width, frame.Height);
            }
            else runtime.InvokeVoid("paintGuide");
        }
        var offset = 0;
        for (var i = 0; i < frame.Cells.Length; i++)
        {
            var c = frame.Cells[i];
            if (!repaint && c == previous[i]) continue;
            if (repaint && c == default) { previous[i] = default; continue; }
            previous[i] = c;
            cells[offset++] = (byte)(i % Width);
            cells[offset++] = (byte)(i / Width);
            cells[offset++] = c.Background.R;
            cells[offset++] = c.Background.G;
            cells[offset++] = c.Background.B;
            cells[offset++] = c.Foreground.R;
            cells[offset++] = c.Foreground.G;
            cells[offset++] = c.Foreground.B;
            cells[offset++] = (byte)c.Glyph;
            cells[offset++] = (byte)(c.Glyph >> 8);
        }
        if (vectors != null || offset != 0 || repaint)
            runtime.InvokeVoid("paintStage", cells.AsSpan(0, offset).ToArray(), game?.Board.Title ?? "Soundings", game?.Board.Solved == true,
                vectors?.Packet(), repaint, scene.Paused);
        repaint = false;
    }
}
