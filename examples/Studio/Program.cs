using Masrah;

// No network or external assets. Try pasting text, Tab, Enter and mouse clicks.
using var lifetime = new CancellationTokenSource();
var app = Stage.Create().WithMouse().WithTheme(Themes.Synthwave)
    .AddScene(new Studio(lifetime.Token)).AddScene<Screening>();
try { return await app.RunAsync<Studio>(); }
finally { await lifetime.CancelAsync(); }

sealed class Studio(CancellationToken token) : Scene
{
    private readonly TextField title = new();
    private int? progress;

    public override void Draw(Frame f)
    {
        var panel = f.Panel(f.Bounds.Center(66, 17), " MASRAH / STUDIO ");
        f.Text(panel.Row(1), "Give your short film a title", f.Theme.Primary, CellStyle.Bold);
        if (progress is not null)
        {
            f.Text(panel.Row(5), $"Processing frames   {progress}%");
            f.Progress(panel.Row(7), progress / 100.0);
            return;
        }
        var submit = f.Field("title", panel.Row(3, 4), title, "TITLE", "Midnight Express");
        if (f.Button("render", panel.Row(9, 3), "RENDER FILM") || submit)
        {
            progress = 0;
            _ = ProduceAsync();
        }
    }

    private async Task ProduceAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        try
        {
            for (var i = 5; i <= 100 && await timer.WaitForNextTickAsync(token); i += 5) Stage.Post(i);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    public override void OnMessage(object message)
    {
        if (message is not int value) return;
        progress = value;
        if (value == 100)
        {
            progress = null;
            NavigateTo<Screening>(Transitions.Curtains(2.Seconds(), "PREMIERE", title.IsEmpty ? "Midnight Express" : title.Text));
        }
    }
}

sealed class Screening : Scene
{
    public override void Draw(Frame f)
    {
        f.Center(Panel.Rounded(Text.Create("Ready!   /   Enter: another film   /   Esc: quit")));
        if (f.Input.Pressed(ConsoleKey.Enter)) NavigateTo<Studio>(Transitions.Wipe(500.Milliseconds()));
    }
}
