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
    private static IEnumerable<string> Members<[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(
        System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicMethods)] T>() => typeof(T).GetMethods()
        .Where(m => m.DeclaringType == typeof(T) && !m.IsSpecialName)
        .Select(m => $"{typeof(T).Name}.{m.Name}({string.Join(", ", m.GetParameters().Select(p => p.Name))})");

    private static readonly Lazy<string[]> Index = new(() => Members<Canvas>().Concat(Members<Frame>())
        .Concat(Members<Stage>()).Concat(Members<MasrahApp>()).Concat(Members<PixelSurface>())
        .Concat(Members<Sketch>()).Concat(Members<Masrah.Charts.SeriesChart>()).Order().ToArray());

    [JSInvokable]
    public string Search(string query) => string.Join('\n', Index.Value.Where(s => s.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(30));

    [JSInvokable]
    public string Preview(string example, int columns, int rows, int value, int palette)
    {
        var theme = Theme.All[Math.Clamp(palette, 0, Theme.All.Count - 1)];
        var preview = Stage.Create().WithTheme(theme).Draw(f => ComponentGallery.Paint(f, example, value));
        var c = preview.RenderAt(Math.Clamp(columns, 24, 120), Math.Clamp(rows, 8, 36), TimeSpan.Zero, snapshot: true);
        return System.Text.Json.JsonSerializer.Serialize(c.Cells.Select(cell => new[] { cell.Glyph.ToString(),
            $"#{cell.Foreground.R:X2}{cell.Foreground.G:X2}{cell.Foreground.B:X2}",
            $"#{cell.Background.R:X2}{cell.Background.G:X2}{cell.Background.B:X2}" }).ToArray(), PreviewJson.Default.StringArrayArray);
    }

    [JSInvokable]
    public string Example(string name) => ComponentGallery.Source(name);

    private const int Width = 120, Height = 40;
    private BrowserDriver? driver;
    private readonly Cell[] previous = new Cell[Width * Height];
    private readonly byte[] cells = new byte[Width * Height * 10];
    private Stage scene = null!;
    private Soundings? bay;
    private Soundings.GuidePrint? lastPrint;
    private readonly Dictionary<int, byte[]> illustrations = [];
    private PrismRelay? game;
    private Acre? acre;
    private bool wasVector, repaint;
    private int artWidth, artHeight;
    private double epoch = -1;

    [JSInvokable]
    public void Switch(bool puzzle, bool reduced, bool lanterns)
    {
        driver?.Stop();
        game = puzzle ? new PrismRelay() : null;
        acre = lanterns ? new Acre(serial: true) : null;
        if (acre != null)
            for (int id = 0; id < 4; id++) runtime.InvokeVoid("acrePlate", id, acre.Illustration(id));
        bay = puzzle || lanterns ? null : new Soundings(serial: true);
        scene = game?.Create() ?? acre?.Create() ?? bay!.Create();
        scene.WithDisplay(new(NoMotion: reduced)).ExitOnEscape(false);
        driver=new BrowserDriver(Paint);
        _ = scene.WithDriver(driver).RunAsync();
        repaint = true;
        epoch = -1;
    }

    [JSInvokable]
    public void Refresh(string quality, int artWidth, int artHeight)
    {
        bay?.ConfigureDisplay(quality, artWidth, artHeight);
        (this.artWidth, this.artHeight) = (artWidth, artHeight);
        if (acre != null) acre.Projection.Enabled = quality != "cells";
        if (game != null) game.Projection.Enabled = quality != "cells";
        repaint = true;
        scene.Invalidate();
    }

    [JSInvokable]
    public void Key(string code, string text, bool shift)
    {
        // The browser owns navigation away from a stage. Never strand a stopped driver.
        if (code == "KeyQ" && !scene.Input.Editing) return;
        var name = code.Replace("ArrowLeft", "LeftArrow").Replace("ArrowRight", "RightArrow")
            .Replace("ArrowDown", "DownArrow").Replace("ArrowUp", "UpArrow");
        if (name.StartsWith("Key")) name = name[3..];
        if (name.StartsWith("Digit")) name = "D" + name[5..];
        if (name == "Space") name = "Spacebar";
        if (Enum.TryParse<ConsoleKey>(name, out var key)) driver?.Send(new KeyInput(key, text.Length == 1 ? text[0] : '\0', shift ? ConsoleModifiers.Shift : 0));
    }
    [JSInvokable]
    public void Hover(int x, int y) => driver?.Send(new MouseInput(MouseKind.Move, 3, x, y));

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
        var vectors = bay?.Vectors ?? acre?.Projection.Picture ?? game?.Projection.Picture;
        if ((vectors != null) != wasVector) repaint = true;
        wasVector = vectors != null;
        var nextPrint = bay?.Print;
        if (acre?.Stamp is { } card)
            nextPrint = new Soundings.GuidePrint(10 + card.Index, card.Title, card.Slot,
                (int)Math.Round(artWidth * (double)card.Slot.Width / frame.Width),
                (int)Math.Round(artHeight * (double)card.Slot.Height / (frame.Height - 2)));
        if (nextPrint != lastPrint || repaint && lastPrint != null)
        {
            lastPrint = nextPrint;
            if (lastPrint is { } print)
            {
                if (!illustrations.TryGetValue(print.Subject, out var packet))
                    illustrations[print.Subject] = packet = acre != null ? acre.Illustration(print.Subject - 6) : bay!.PrintPacket(print.Subject);
                var slot = print.Slot;
                runtime.InvokeVoid("paintGuide", packet, print.Title, print.Width, print.Height,
                    slot.X, slot.Y, slot.Width, slot.Height, frame.Width, frame.Height, print.Subject);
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
            runtime.InvokeVoid("paintStage", cells.AsSpan(0, offset).ToArray(), game?.Board.Title ?? (acre != null ? "Lanterns of Acre" : "Soundings"), game?.Board.Solved == true,
                vectors?.Packet(), repaint, scene.Paused);
        repaint = false;
    }
}
