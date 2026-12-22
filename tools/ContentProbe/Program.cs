using Masrah;
using Masrah.Markdown;
using System.Diagnostics;
using System.Text.Json;

if (args is ["--scroll-sample"])
{
    var surface = new Canvas(96, 25);
    var encoder = new AnsiWriter { AllowScrollRegions = true };
    using var output = Console.OpenStandardOutput();
    foreach (var pos in new[] { 0, 1, 5, 3 })
    {
        surface.Clear(default);
        surface.Text(0, 0, "Header", Rgb.Cyan);
        surface.Text(0, 24, "Status", Rgb.White);
        for (int y = 1; y < 24; y++) surface.Text(0, y, $"{y + pos:000} " + new string((char)('A' + (y + pos) % 26), 60) + "  界📍", Rgb.White);
        surface.HintScroll(new(0, 1, 96, 23), pos switch { 1 => 1, 5 => 4, 3 => -2, _ => 0 });
        output.Write(encoder.RenderUtf8(surface));
    }
    return;
}

var report = new List<object>();
void Measure(string scenario, int operations, Func<int> action, int batches = 7)
{
    for (int i = 0; i < Math.Min(operations, 10); i++) action();
    var times = new double[batches];
    long allocated = 0, work = 0;
    for (int b = 0; b < batches; b++)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        long time = Stopwatch.GetTimestamp();
        for (int i = 0; i < operations; i++) work += action();
        times[b] = Stopwatch.GetElapsedTime(time).TotalMicroseconds / operations;
        allocated += GC.GetAllocatedBytesForCurrentThread() - before;
    }
    Array.Sort(times);
    var entry = new { scenario, operations, batches, medianUs = Math.Round(times[batches / 2], 2),
        bytesAllocated = allocated / operations / batches, output = work / operations / batches };
    Console.WriteLine(JsonSerializer.Serialize(entry));
    report.Add(entry);
}

foreach (int count in new[] { 1, 16, 64, 256, 1024 })
{
    var c = new Canvas(120, 40) { NativeImages = true };
    var image = new RgbImage(1, 1, [0, 255, 128]);
    for (int i = 0; i < count; i++) c.Images.Add(new(i % 120, i / 120, 1, 1, image));
    var writer = new AnsiWriter { ImagePixels = new(1, 2) };
    Measure($"stationary placements {count}", count > 128 ? 8 : 100, () => writer.RenderUtf8(c).Length);
}
var grid = new Canvas(120, 40);
var diff = new AnsiWriter();
diff.AllowScrollRegions = true;
int offset = 0;
for (int y = 0; y < 40; y++) grid.Row(y).Fill(new Cell((char)('A' + y % 26), Rgb.White, default));
Measure("one row scroll", 150, () =>
{
    grid.Cells.AsSpan(grid.Width).CopyTo(grid.Cells);
    grid.Row(39).Fill(new Cell((char)('A' + offset++ % 26), Rgb.White, default));
    grid.HintScroll(grid.Bounds, 1);
    return diff.RenderUtf8(grid).Length;
});
var doc = new MarkdownDocument(string.Concat(Enumerable.Repeat("A **rich** paragraph across multiple columns, repeated.\n\n", 10_000)));
int width = 0;
Measure("10k reflow", 1, () => doc.Layout(100 + width++ % 2).Rows.Count);
using var reader = new VirtualDocument("probe", doc);
var stage = Stage.Create().Draw(f => f.Widget(reader, f.Bounds));
Measure("10k visible reflow + paint", 40, () =>
{
    stage.RenderAt(100 + width++ % 2, 40, TimeSpan.Zero);
    return reader.Flow.MeasuredCount;
});
foreach (var sample in new[] { "Sample line", "مرحبا 界 👩‍💻" })
{
    var editor = new MarkdownEditor(string.Concat(Enumerable.Repeat(sample + "\n", 100_000)), 50_000);
    var input = new KeyInput(ConsoleKey.X, 'x');
    Measure($"100k edit {sample}", 2, () => { editor.Handle(input); return editor.Line; });
}
if (args.Contains("--stress"))
{
    var source = string.Concat(Enumerable.Range(0, 100_000).Select(i => $"Row {i} [link](#abc) · مرحبا 👨‍👩‍👧‍👧.\n\n"));
    var watch = Stopwatch.StartNew();
    using var huge = new VirtualDocument("large", new MarkdownDocument(source));
    Console.WriteLine($"100k mixed paragraphs parse+index: {watch.Elapsed.TotalMilliseconds:F1} ms");
    var app = Stage.Create().Draw(f => f.Widget(huge, f.Bounds));
    var rng = new Random(23);
    Measure("100k random seek and reflow", 12, () =>
    {
        int item = rng.Next(0, 99_900);
        huge.Flow.ScrollToItem(item);
        app.RenderAt(rng.Next(80, 270), 50, TimeSpan.Zero);
        if (huge.Flow.Capture().Index != item) throw new InvalidOperationException("Lost anchor");
        return huge.Flow.MeasuredCount;
    });
    var field = new MarkdownEditor(string.Concat(Enumerable.Repeat("hello 👋\n", 100_000)), 50_000);
    var target = new Canvas(120, 40);
    field.Draw(target, target.Bounds, MarkdownThemes.GitHubDark);
    Measure("100k edit and source paint", 12, () =>
    {
        field.Handle(new KeyInput(ConsoleKey.X, 'x'));
        field.Draw(target, target.Bounds, MarkdownThemes.GitHubDark);
        return field.Line;
    });
    var viewport = new ImageInspector();
    var canvas4k = new Canvas(384, 108) { NativeImages = true };
    var picture = new RgbImage(256, 256, new byte[3 * 256 * 256]);
    viewport.Draw(canvas4k, canvas4k.Bounds, picture, ImageProtocol.Sixel, new(10, 20), default, 0);
    viewport.Handle(new MouseInput(MouseKind.WheelUp, 0, 190, 50) { Steps = 24 });
    canvas4k.Clear(default);
    viewport.Draw(canvas4k, canvas4k.Bounds, picture, ImageProtocol.Sixel, new(10, 20), default, .1,
        new(default, default, TimeSpan.FromMilliseconds(50), default));
    Console.WriteLine($"4K 8x preview under backpressure: {viewport.SampleCount} samples in {canvas4k.Images.Count} tiles");
    canvas4k.Clear(default);
    viewport.Draw(canvas4k, canvas4k.Bounds, picture, ImageProtocol.Sixel, new(10, 20), default, .4);
    Console.WriteLine($"4K 8x at rest: {viewport.SampleCount} samples in {canvas4k.Images.Count} tiles");
}
if (args.FirstOrDefault(p => p.EndsWith(".json", StringComparison.Ordinal)) is { } path)
    File.WriteAllText(path, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
