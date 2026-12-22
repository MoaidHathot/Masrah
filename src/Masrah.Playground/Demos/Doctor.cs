namespace Masrah.Playground;

public sealed class Doctor : Scene
{
    private string last = "Press a key, click, scroll or paste to test input.";
    private readonly Compatibility evidence = new();
    private int selection;
    public bool Laboratory { get; set; }
    private string selected = "Color";
    private readonly RgbImage target = new(2, 2, [255, 200, 20, 255, 70, 140, 60, 240, 240, 120, 80, 255]);
    public override void OnInput(InputEvent input)
    {
        evidence.Observe(input);
        if (input is KeyInput k)
        {
            if (k.Key == ConsoleKey.L) Laboratory = !Laboratory;
            if (Laboratory && k.Key == ConsoleKey.UpArrow) selection--;
            if (Laboratory && k.Key == ConsoleKey.DownArrow) selection++;
            if (Laboratory && k.Key is ConsoleKey.Y or ConsoleKey.N) evidence.Verify(selected, k.Key == ConsoleKey.Y);
            if (Laboratory && k.Key == ConsoleKey.M) Stage.WithMouse(Stage.Display.NoMouse);
        }
        last = input switch
        {
            KeyInput key => $"Key: {key.Modifiers} {key.Key}",
            MouseInput m => $"Pointer: {m.Kind} {m.X},{m.Y} button {m.Button}",
            PasteInput p => $"Paste: {p.Text.Length} UTF-16 units",
            _ => last
        };
    }
    public override void Draw(Frame f)
    {
        var box = f.Panel(f.Bounds.Center(82, 28), " TERMINAL DIAGNOSTICS ");
        var caps = f.Capabilities;
        var t = f.Theme;
        var reports = f.Reports;
        if (Laboratory)
        {
            var rows = evidence.Inspect(f).ToArray();
            selection = Math.Clamp(selection, 0, rows.Length - 1); selected = rows[selection].Feature;
            f.Text(box, "COMPATIBILITY     VALUE             EVIDENCE       VERIFIED", t.Accent, CellStyle.Bold);
            int count = Math.Min(rows.Length, Math.Max(0, box.Height - 6));
            int start = Math.Clamp(selection - count / 2, 0, rows.Length - count);
            for (int i = 0; i < count; i++)
            {
                var feature = rows[start + i];
                string test = feature.Verified switch { true => "PASS", false => "FAIL", _ => "untested" };
                bool active = start + i == selection;
                string value = feature.Value + new string(' ', Math.Max(1, 18 - DisplayText.Width(feature.Value)));
                f.Text(box.Row(1 + i), $"{(active ? '>' : ' ')} {feature.Feature,-16}{value}{feature.Source,-15}{test}", active ? t.Accent : t.Text);
            }
            f.Image(box.Row(count + 1, 2).SplitLeft(8).Left, target, ImageFit.Stretch);
            f.Text(box.Row(count + 3), last, t.Success);
            f.Text(box.Row(count + 4), "Arrows select  Y/N confirm  M mouse  L reports  Esc exit", t.Muted);
            return;
        }
        var cell = f.CellSize is { } pixels ? $"{pixels.Width} x {pixels.Height} ({(reports?.PixelsFresh == true ? "reported" : "configured/default")})" : "unknown";
        var terminal = Environment.GetEnvironmentVariable("TERM_PROGRAM") ?? Environment.GetEnvironmentVariable("TERM") ?? "unknown";
        f.Text(box, $"Terminal hint   {terminal}", t.Primary, CellStyle.Bold);
        f.Text(box.Row(1), $"Drawable cells  {f.Bounds.Width} x {f.Bounds.Height}");
        f.Text(box.Row(2), $"Cell pixels     {cell}");
        f.Text(box.Row(3), $"Color policy    {caps.Colors}   /   {(caps.Ascii ? "ASCII" : "Unicode")}");
        f.Text(box.Row(4), $"Sixel report    {(reports?.DeviceAttributesReceived != true ? "unknown" : reports.Sixel ? "supported" : "not advertised")}");
        f.Text(box.Row(5), $"Current images  {f.NativeProtocol?.ToString() ?? "block fallback"} ({reports?.ImageSource(Stage.Display, f.NativeProtocol) ?? CapabilitySource.Unknown})");
        f.Text(box.Row(6), $"Links (inferred) {caps.Hyperlinks}   Sync ({(reports?.Mode(2026) != null ? "reported" : "inferred")}) {caps.SynchronizedUpdates}");
        f.Text(box.Row(7), $"Reduced motion  {caps.ReducedMotion}   Interactive   {caps.Interactive}");
        f.Text(box.Row(9), "VISUAL TEST   /   look for a smooth ramp and four image colors", t.Accent);
        for (var i = 0; i < box.Width; i++) f.Canvas.Set(box.X + i, box.Y + 10, '=', t.Spectrum(i / (double)box.Width));
        f.Text(box.Row(12), "Widths: [ABC] [abc] [123] [大x]  /  ▘▝▖▗  ⣿⣷⣤⣀  █▇▅▂");
        f.Image(box.Row(13, 4).SplitLeft(12).Left, target, ImageFit.Stretch);
        if (f.Input.KeyEvents.LastOrDefault() is { Enhanced: true } k) last = $"{k.Kind}: {k.Key} ({k.Flags}) U+{k.CodePoint:X4}";
        f.Text(box.Row(17), $"Reported name   {reports?.TerminalName ?? "unknown"} {reports?.TerminalVersion}");
        f.Text(box.Row(18), $"Kitty graphics  {reports?.KittyGraphics?.ToString() ?? "unknown"} (reported)");
        f.Text(box.Row(19), $"Kitty keyboard  {reports?.KittyKeyboardFlags?.ToString() ?? "unknown"} (reported flags)   Active: {reports?.KeyboardEnabled == true}");
        f.Text(box.Row(20), $"Mode reports    sync {Mode(2026)}, paste {Mode(2004)}, mouse {Mode(1006)}");
        f.Text(box.Row(22), last, t.Success);
        f.Text(box.Row(23), "L compatibility lab  Esc exit. Try --keyboard, --ascii or --image blocks.", t.Muted);
        string Mode(int id) => reports?.Mode(id) switch { 0 => "unsupported", 1 or 3 => "on", 2 or 4 => "off", _ => "unknown" };
    }
}
