namespace Masrah.Playground;

// A working, offline form. All controls and their editing state survive redraws.
public sealed class ScreeningRoom : Scene
{
    private readonly TextInput url = TextInput.Create("url").Label("VIDEO").Placeholder("https://example.org/film")
        .Required("Paste a video link").ValidateUrl();
    private readonly TextInput question = TextInput.Multiline("question", rows: 2).Label("QUESTION / optional")
        .Placeholder("What caught your eye?");
    private readonly Select mode = Select.Create("mode").Label("SCREENING").Options("Matinee", "Premiere", "After hours");
    private readonly RadioGroup length = RadioGroup.Create("length").Label("CUT").Options("Trailer", "Short", "Full");
    private readonly Checkbox captions = Checkbox.Create("captions").Label("Include captions");
    private readonly Toggle lights = Toggle.Create("lights").Label("Dim the lights");
    private readonly TextInput code = TextInput.Password("code", 8).Label("DEMO CODE / masked");
    private readonly Dialog clear = new("reset", "Clear draft", "Remove all entries and start again?");
    private readonly Form form;
    private readonly CommandPalette commands;
    private string? notice;
    private int count;

    public ScreeningRoom()
    {
        form = Form.Create("REEL CLUB   /   NEW SCREENING").WithWidth(58)
            .Add(url).Add(question).Add(mode).Add(length).Add(captions).Add(lights).Add(code)
            .SubmitButton("QUEUE SCREENING");
        form.Submitted += data => notice = $"Queued #{++count}  /  {data.Text("mode")}  /  {data.Text("length")}";
        commands = new CommandPalette("commands",
            new("Load example", () => url.Value = "https://example.org/midnight-express"),
            new("Change palette", () => Stage.NextTheme()),
            new("Clear draft", () => clear.Open()));
        clear.Closed += confirmed =>
        {
            if (!confirmed) return;
            url.Value = question.Value = code.Value = "";
            captions.Value = lights.Value = false;
            mode.SelectedIndex = length.SelectedIndex = 0;
            notice = "Draft cleared";
        };
    }

    public override void OnKey(KeyInput key)
    {
        if (key.Control && key.Key == ConsoleKey.P) commands.Open();
        if (key.Control && key.Key == ConsoleKey.R) clear.Open();
    }

    public override void Draw(Frame f)
    {
        var t = f.Theme;
        var wide = f.Bounds.Width >= 100;
        var screen = f.Bounds.Center(wide ? 100 : form.Width, form.Height + 2);
        var (left, right) = screen.SplitLeft(form.Width, 2);
        f.Widget(form, left.Row(0, screen.Height - 2));
        f.Tooltip("code", "For demonstration only. Try any eight characters.");
        if (wide && right.Height >= 18)
        {
            var preview = f.Panel(right.Row(0, 16), "PREVIEW   /   OFFLINE");
            f.Text(preview.Row(1), "N O W   S H O W I N G", t.Primary, CellStyle.Bold);
            f.Text(preview.Row(3), url.Value.Length == 0 ? "Waiting for a film..." : url.Value);
            f.Text(preview.Row(5), mode.Value, t.Secondary, CellStyle.Bold);
            f.Text(preview.Row(6), length.Value);
            f.Text(preview.Row(8), captions.Value ? "CC   Captions on" : "--   No captions", t.Accent);
            f.Text(preview.Row(9), lights.Value ? "House lights down" : "House lights up");
            f.Text(preview.Row(12), $"{count} queued", t.Success);
        }
        f.Text(screen.Row(screen.Height - 1), "Tab focus   Ctrl+P commands   Ctrl+R reset   Esc exit", t.Muted);
        if (notice is not null) { f.Notify(notice); notice = null; }
        f.Center(commands);
        f.Center(clear);
    }
}
